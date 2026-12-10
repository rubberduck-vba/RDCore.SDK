using System.Text.Json;
using Microsoft.Extensions.Configuration;
using RDCore.SDK.Model;
using RDCore.SDK.Model.AST.Declarations;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Model.Symbols;
using RDCore.SDK.Model.Symbols.Abstract;
using RDCore.SDK.Model.Symbols.VBProject;
using RDCore.SDK.Model.Types.Intrinsic;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Runtime.Libraries;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The rules of an execution policy for the libraries and members of a category (<see cref="ExecutionPolicy.Rules"/>): each at least as strict as the rule
/// it is under, or reported and ignored; a call decided by the strictest of every rule that matches it, whichever policy it came from.
/// </summary>
[TestClass]
public sealed class ExecutionPolicyRulesTests
{
    private static readonly Uri Root = new("file:///c:/ws/");
    private static readonly Uri Module = new("file:///c:/ws/Module1.bas");
    private static readonly SourceRange Range = new(1, 1, 1, 9);

    // the policy the settings say, as the platform binds them from its settings file, and what is wrong with them.
    private static (ExecutionPolicy Policy, IReadOnlyList<ExecutionPolicyIssue> Issues) Bound(string json)
    {
        var options = new SdkExecutionPolicyOptions();
        new ConfigurationBuilder().AddJsonStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))).Build().Bind(options);
        return (options.ToPolicy(out var issues), issues);
    }

    private static ExecutionTarget Import(string library, string entryPoint, string? alias = null)
        => ExecutionTarget.Of(Declared(library, entryPoint, alias))!.Value;

    private static VBExternalFunctionMemberSymbol Declared(string library, string name, string? alias = null)
        => new(Root, Module, name, ScopeKind.Module, SymbolKindExt.Function, VBLongType.TypeInfo, Range, Range,
            AccessModifier.Private, true, library, alias);

    private static ExecutionTarget Created(string progId)
        => ExecutionTarget.Of(ExternalCallRequest.ForObject(new ExternalObjectRequest(ExternalObjectSource.Create, progId)), out _)!.Value;

    [TestMethod]
    public void ARuleLessStrictThanItsCategory_IsReported_AndIgnored_SoTheCategoryDecides()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Mode": "Block", "Rules": { "kernel32!GetTickCount": { "Mode": "Allow" } } } }""");

        var issue = issues.Single();
        Assert.AreEqual((ExecutionPolicyIssueKind.LessStrict, "kernel32!GetTickCount", (string?)null), (issue.Kind, issue.Key, issue.ParentKey));
        StringAssert.Contains(issue.ToString(), "is less strict than LibraryImports");
        Assert.IsFalse(policy.HasRules(ExecutionCategory.LibraryImports));
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "GetTickCount")).Mode);
    }

    [TestMethod]
    public void ARuleStricterThanItsCategory_DecidesItsCalls_AndNoOther()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Rules": { "kernel32!VirtualAlloc": { "Mode": "Halt" } } } }""");

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "VirtualAlloc")).Mode);
        Assert.AreEqual(ExecutionPolicyMode.Allow, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "GetTickCount")).Mode);
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.StrictestMode(ExecutionCategory.LibraryImports));
        Assert.IsFalse(policy.IsPassThrough, "a rule that halts is something to do");
    }

    // what a rule leaves out is the rule it is under's: leaving the audit out is not asking for less of it.
    [TestMethod]
    public void ARuleThatLeavesOutTheAudit_KeepsItsCategorysAudit_AndHalts()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Audit": "Refused", "Rules": { "kernel32!VirtualAlloc": { "Mode": "Halt" } } } }""");

        Assert.IsEmpty(issues);
        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.Refused),
            policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "VirtualAlloc")));
    }

    // a member's rule is under its library's, not only its category's: a member is never let through a library that refuses.
    [TestMethod]
    public void AMembersRule_LessStrictThanItsLibrarys_IsReported_AndTheLibraryDecides()
    {
        var (policy, issues) = Bound("""
            { "LibraryImports": { "Rules": { "kernel32": { "Mode": "Block" }, "kernel32!GetTickCount": { "Mode": "Allow" } } } }
            """);

        var issue = issues.Single();
        Assert.AreEqual((ExecutionPolicyIssueKind.LessStrict, "kernel32"), (issue.Kind, issue.ParentKey));
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "GetTickCount")).Mode);
    }

    // an object's member is under each of its parts before a '.': a versioned ProgID's rule is under the unversioned one's.
    [TestMethod]
    public void AVersionedProgIdsRule_LessStrictThanTheUnversionedOnes_IsReported()
    {
        var (policy, issues) = Bound("""
            { "Automation": { "Rules": { "Excel.Application": { "Mode": "Halt" }, "Excel.Application.16": { "Mode": "Block" } } } }
            """);

        var issue = issues.Single();
        Assert.AreEqual(("Excel.Application.16", "excel.application"), (issue.Key, issue.ParentKey));
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.RuleFor(ExecutionCategory.Automation, Created("Excel.Application.16")).Mode);
    }

    [TestMethod]
    [DataRow("Excel.Application", "Excel.Application.16", ExecutionPolicyMode.Halt, DisplayName = "a versioned ProgID, by the unversioned rule")]
    [DataRow("Excel", "Excel.Application", ExecutionPolicyMode.Halt, DisplayName = "a class, by its library's rule")]
    [DataRow("Excel.App", "Excel.Application", ExecutionPolicyMode.Allow, DisplayName = "not by a rule that is only the start of its name")]
    [DataRow("Excel", "ExcelTools.Grid", ExecutionPolicyMode.Allow, DisplayName = "not by a library whose name starts its own")]
    public void AnObject_IsMatchedByTheRulesOfItsLibrary_AndOfEachPartOfItsName(string key, string progId, ExecutionPolicyMode expected)
    {
        var (policy, _) = Bound($$"""{ "Automation": { "Rules": { "{{key}}": { "Mode": "Halt" } } } }""");

        Assert.AreEqual(expected, policy.RuleFor(ExecutionCategory.Automation, Created(progId)).Mode);
    }

    [TestMethod]
    [DataRow("LibraryImports", "!VirtualAlloc", ExecutionPolicyIssueKind.BadKey)]
    [DataRow("LibraryImports", "kernel32!", ExecutionPolicyIssueKind.BadKey)]
    [DataRow("Automation", "Excel.", ExecutionPolicyIssueKind.BadKey)]
    [DataRow("ProcessLaunch", "notepad", ExecutionPolicyIssueKind.NoTargets)]
    [DataRow("FileIO", "kernel32", ExecutionPolicyIssueKind.NoTargets)]
    public void ARuleWhoseKeyNamesNoTarget_IsReported_AndIgnored(string category, string key, ExecutionPolicyIssueKind kind)
    {
        var (policy, issues) = Bound($$"""{ "{{category}}": { "Rules": { "{{key}}": { "Mode": "Halt" } } } }""");

        Assert.AreEqual(kind, issues.Single().Kind);
        Assert.IsTrue(policy.IsPassThrough, "nothing is kept of the rule");
    }

    // a rule the settings bind with nothing set is said so, not dropped unseen: a misspelt field, or a drive-letter path, which the settings split at its ':'
    // into the key C. Its Halt is lost either way, and the warning is the one place the administrator learns it.
    [TestMethod]
    [DataRow("""{ "kernel32": { "Mod": "Halt" } }""", "kernel32", DisplayName = "a misspelt field")]
    [DataRow("""{ "C:\\Windows\\System32\\kernel32.dll": { "Mode": "Halt" } }""", "C", DisplayName = "a drive-letter path as the key")]
    public void ARuleThatSetsNothing_IsReported_NamingTheKeyTheSettingsRead(string rules, string key)
    {
        var (policy, issues) = Bound($$"""{ "LibraryImports": { "Rules": {{rules}} } }""");

        var issue = issues.Single();
        Assert.AreEqual((ExecutionPolicyIssueKind.NothingSet, key), (issue.Kind, issue.Key));
        StringAssert.Contains(issue.ToString(), "drive-letter path");
        Assert.IsTrue(policy.IsPassThrough, "nothing is kept of the rule");
    }

    // rules nested in a rule are not read, and said so; the rule they are in still applies.
    [TestMethod]
    public void RulesNestedInARule_AreReported_AndTheRuleStillApplies()
    {
        var (policy, issues) = Bound("""
            { "LibraryImports": { "Rules": { "kernel32": { "Mode": "Block", "Rules": { "VirtualAlloc": { "Mode": "Allow" } } } } } }
            """);

        Assert.AreEqual(ExecutionPolicyIssueKind.NestedRules, issues.Single().Kind);
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "VirtualAlloc")).Mode);
    }

    [TestMethod]
    public void ARuleThatSaysWhatItsCategorySays_IsLeftOut_WithNothingReported()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Mode": "Block", "Rules": { "kernel32": { "Mode": "Block" } } } }""");

        Assert.IsEmpty(issues);
        Assert.IsFalse(policy.HasRules(ExecutionCategory.LibraryImports));
    }

    // a library is its file: with or without .dll, a folder, or another case.
    [TestMethod]
    [DataRow("kernel32")]
    [DataRow("KERNEL32.DLL")]
    [DataRow(@"C:\Windows\System32\kernel32.dll")]
    [DataRow("/usr/lib/kernel32.dll")]
    public void ALibrary_IsMatchedByItsFileName(string library)
    {
        var (policy, _) = Bound("""{ "LibraryImports": { "Rules": { "Kernel32.dll": { "Mode": "Halt" } } } }""");

        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.RuleFor(ExecutionCategory.LibraryImports, Import(library, "Sleep")).Mode);
    }

    // two keys that name one library are one rule, the stricter, and said so: whoever wrote both learns that they are one.
    [TestMethod]
    public void TwoKeysThatNameOneLibrary_AreOneRule_TheStricter_AndReported()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Rules": { "kernel32": { "Mode": "Block" }, "kernel32.dll": { "Mode": "Halt" } } } }""");

        var issue = issues.Single();
        Assert.AreEqual((ExecutionPolicyIssueKind.SameTarget, "kernel32.dll", "kernel32"), (issue.Kind, issue.Key, issue.SameAs));
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "Sleep")).Mode);
    }

    // the entry point is the export the call reaches: the Alias, as written for binding, and canonical for the rules.
    [TestMethod]
    public void ADeclaresEntryPoint_IsItsAlias_AsWrittenForBinding_AndMatchedWhateverItsCase()
    {
        var declared = Declared("Kernel32", "Allocate", "VirtualAlloc");
        var (policy, _) = Bound("""{ "LibraryImports": { "Rules": { "kernel32!virtualalloc": { "Mode": "Halt" } } } }""");

        Assert.AreEqual("VirtualAlloc", ExecutionTarget.EntryPointOf(declared));
        Assert.AreEqual(new ExecutionTarget("kernel32", "virtualalloc"), ExecutionTarget.Of(declared));
        StringAssert.StartsWith(new ExternalCallRequest(declared, []).Describe(), "Kernel32!VirtualAlloc(");
        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.RuleFor(ExecutionCategory.LibraryImports, ExecutionTarget.Of(declared)).Mode);
        Assert.AreEqual(new ExecutionTarget("kernel32", "#123"), Import("kernel32", "Tick", "#123"));
    }

    // a call's rule is the strictest of every rule that matches it, in its mode and in its audit; the key named is the one that sets its mode.
    [TestMethod]
    public void ACallsRule_IsTheStrictestOfEveryRuleThatMatchesIt()
    {
        var (policy, _) = Bound("""
            { "LibraryImports": { "Rules": { "kernel32": { "Mode": "Block", "Audit": "All" }, "kernel32!VirtualAlloc": { "Mode": "Halt" } } } }
            """);

        var rule = policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "VirtualAlloc"), null, out var key);

        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.All), rule);
        Assert.AreEqual("kernel32!virtualalloc", key);
    }

    // a rule that only audits more sets no mode: the category is what refused.
    [TestMethod]
    public void ARuleThatOnlyAuditsMore_IsNotNamedAsWhatRefused()
    {
        var (policy, _) = Bound("""{ "LibraryImports": { "Mode": "Block", "Rules": { "kernel32": { "Audit": "All" } } } }""");

        var rule = policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "Sleep"), null, out var key);

        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Block, ExecutionAuditLevel.All), rule);
        Assert.IsNull(key);
    }

    // a category made stricter after the settings are read (AllowDllImports off) is never loosened by a rule that was valid under the category as written.
    [TestMethod]
    public void ACategoryMadeStricterLater_IsNotLoosenedByItsRules()
    {
        var (policy, issues) = Bound("""{ "LibraryImports": { "Rules": { "kernel32": { "Audit": "All" } } } }""");

        var raised = policy.Allowing(allowDllImports: false, allowAutomation: true);

        Assert.IsEmpty(issues);
        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Block, ExecutionAuditLevel.All),
            raised.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "Sleep")));
    }

    // a built program runs under the stricter of two policies: neither loosens the other, whichever side its rules are on.
    [TestMethod]
    public void TheStricterOfTwoPolicies_KeepsTheRulesOfBoth_InEitherOrder()
    {
        var (halting, _) = Bound("""{ "LibraryImports": { "Rules": { "kernel32": { "Mode": "Halt" } } } }""");
        var (blocking, _) = Bound("""{ "LibraryImports": { "Rules": { "kernel32!VirtualAlloc": { "Mode": "Block" } } } }""");
        var call = Import("kernel32", "VirtualAlloc");

        Assert.AreEqual(ExecutionPolicyMode.Halt, halting.Stricter(blocking).RuleFor(ExecutionCategory.LibraryImports, call).Mode);
        Assert.AreEqual(ExecutionPolicyMode.Halt, blocking.Stricter(halting).RuleFor(ExecutionCategory.LibraryImports, call).Mode);
        Assert.AreEqual(ExecutionPolicyMode.Block, ExecutionPolicy.Default.Stricter(blocking).RuleFor(ExecutionCategory.LibraryImports, call).Mode);
        Assert.AreEqual(ExecutionPolicyMode.Block, blocking.Stricter(ExecutionPolicy.Default).RuleFor(ExecutionCategory.LibraryImports, call).Mode);
    }

    // a built program keeps its policy in its image, written and read with the platform's JSON: the rules, internal, are found the same once it is read back.
    [TestMethod]
    [DataRow(false, DisplayName = "the platform's JSON, which a built program's image is written with")]
    [DataRow(true, DisplayName = "System.Text.Json's defaults")]
    public void ThePoliciesRules_AreFoundTheSame_AfterTheyAreSerialized(bool defaults)
    {
        var (policy, _) = Bound("""{ "Automation": { "Rules": { "Excel.Application": { "Mode": "Halt" } } } }""");

        var read = defaults ? JsonSerializer.Deserialize<ExecutionPolicy>(JsonSerializer.Serialize(policy))!
            : PlatformJson.Deserialize<ExecutionPolicy>(PlatformJson.Serialize(policy));

        Assert.IsTrue(read.HasRules(ExecutionCategory.Automation));
        Assert.AreEqual(ExecutionPolicyMode.Halt, read.RuleFor(ExecutionCategory.Automation, Created("Excel.Application.16")).Mode);
        Assert.IsTrue(JsonSerializer.Deserialize<ExecutionPolicy>("{}")!.Rules.IsEmpty, "an image written before rules existed has none");
    }

    // a class and its ProgID are one object: a New, and a call of a member, are matched by both names; the reason names the call's own first.
    [TestMethod]
    public void ANewAndAMemberCall_AreMatchedByTheClass_AndByItsProgId()
    {
        var classes = new LibrarySymbolReader(Root, true).Read([LibraryJson.Read("""
            { "formatVersion": 4, "name": "IWshRuntimeLibrary",
              "classes": [ { "name": "WshShell", "isCreatable": true, "progId": "WScript.Shell", "members": [ { "name": "Run" } ] } ] }
            """)]);
        var shell = classes.OfType<VBClassModuleSymbol>().Single();
        var run = classes.OfType<VBTypeMemberSymbol>().Single(member => member.Name == "Run");
        var (policy, _) = Bound("""
            { "Automation": { "Rules": { "WScript.Shell": { "Mode": "Halt" }, "IWshRuntimeLibrary.WshShell": { "Mode": "Halt" } } } }
            """);

        var creation = ExecutionTarget.Of(new ExternalCallRequest(run, [], Creates: shell), out var createdAlso);
        var call = ExecutionTarget.Of(new ExternalCallRequest(run, []), out var calledAlso);

        Assert.AreEqual((new ExecutionTarget("iwshruntimelibrary", "wshshell"), new ExecutionTarget("wscript", "shell")), (creation, createdAlso));
        Assert.AreEqual((creation, createdAlso), (call, calledAlso));
        policy.RuleFor(ExecutionCategory.Automation, creation, createdAlso, out var key);
        Assert.AreEqual("iwshruntimelibrary.wshshell", key);
        Assert.IsNull(ExecutionTarget.Of(ExternalCallRequest.ForObject(new ExternalObjectRequest(ExternalObjectSource.Get, null, "book.xlsx")), out _),
            "a GetObject by its path names no class");
    }

    // with no rules, nothing more: the category's rule decides, and a call's target is never needed.
    [TestMethod]
    public void APolicyWithNoRules_IsDecidedByItsCategories_AsBefore()
    {
        var (policy, issues) = Bound("""{ "ProcessLaunch": { "Mode": "Block" } }""");

        Assert.IsEmpty(issues);
        Assert.IsTrue(policy.Rules.IsEmpty);
        Assert.IsFalse(policy.HasRules(ExecutionCategory.LibraryImports));
        Assert.AreEqual(ExecutionRule.PassThrough, policy.RuleFor(ExecutionCategory.LibraryImports, Import("kernel32", "Sleep")));
        Assert.IsTrue(Bound("{}").Policy.IsPassThrough);
    }
}
