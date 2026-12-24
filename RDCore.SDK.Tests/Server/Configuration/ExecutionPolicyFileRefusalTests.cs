using System.Globalization;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RDCore.SDK;
using RDCore.SDK.Runtime;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Server.Configuration;

/// <summary>
/// <see cref="SdkExecutionPolicyOptions.ReadFrom"/> refuses a settings file whose policy cannot be used, naming the file and the setting.
/// </summary>
[TestClass]
public sealed class ExecutionPolicyFileRefusalTests
{
    private const string Key = "Configuration:Environment:ExecutionPolicy";

    private static ExecutionPolicy Read(string content, out IReadOnlyList<ExecutionPolicyIssue> issues, out string path, FileShare share = FileShare.ReadWrite)
    {
        var files = new MockFileSystem();
        path = files.Path.GetFullPath("/platform/platform-settings.json");
        files.AddFile(path, new MockFileData(content) { AllowedFileShare = share });
        return SdkExecutionPolicyOptions.ReadFromFile(path, files, _ => { }, out issues);
    }

    private static string Policy(string section) => $$"""{ "Configuration": { "Environment": { "ExecutionPolicy": {{section}} } } }""";

    private static string Refusal(string content, string setting)
    {
        var message = Refusal(content);
        Assert.Contains(setting, message);
        return message;
    }

    private static string Refusal(string content, FileShare share = FileShare.ReadWrite)
    {
        var path = string.Empty;
        var refusal = Assert.ThrowsExactly<InvalidDataException>(() => Read(content, out _, out path, share));
        Assert.Contains(path, refusal.Message);
        return refusal.Message;
    }

    [TestMethod]
    [DataRow("""{ "LibraryImports": { "Mode": "Blok" } }""", ":LibraryImports:Mode", "\"Blok\"", DisplayName = "a mode with an unknown name")]
    [DataRow("""{ "LibraryImports": { "Mode": 7 } }""", ":LibraryImports:Mode", "7", DisplayName = "a number for a mode")]
    [DataRow("""{ "LibraryImports": { "Mode": "1" } }""", ":LibraryImports:Mode", "\"1\"", DisplayName = "a number in a text")]
    [DataRow("""{ "Network": { "Audit": "Everything" } }""", ":Network:Audit", "\"Everything\"", DisplayName = "an unknown audit level")]
    [DataRow("""{ "LibraryImports": [ "Block" ] }""", ":LibraryImports", "Block", DisplayName = "a list for a category")]
    [DataRow("""{ "LibraryImports": "Block" }""", ":LibraryImports", "Block", DisplayName = "a text for a category")]
    [DataRow("\"Block\"", "ExecutionPolicy", "Block", DisplayName = "a text for the policy")]
    [DataRow("""{ "LibraryImports": { "UntrustedFunctions": "kernel32!Beep" } }""", ":UntrustedFunctions", "kernel32!Beep", DisplayName = "a text for a list")]
    [DataRow("""{ "LibraryImports": { "UntrustedFunctions": [ 5 ] } }""", ":UntrustedFunctions", "5", DisplayName = "a number in a list")]
    [DataRow("""{ "Automation": { "Rules": { "Excel": "Block" } } }""", ":Automation:Rules:Excel", "Block", DisplayName = "a text for a rule")]
    [DataRow("""{ "Automation": { "Rules": { "Excel": { "Mode": "Off" } } } }""", ":Rules:Excel:Mode", "\"Off\"", DisplayName = "a rule's unknown mode")]
    [DataRow("""{ "LibraryImports": { "Mod": "Block" } }""", ":LibraryImports:Mod", "Mod", DisplayName = "a misspelt field of a category")]
    [DataRow("""{ "LibaryImports": { "Mode": "Block" } }""", ":LibaryImports", "LibaryImports", DisplayName = "a misspelt category")]
    public void APolicyThatCannotBeUsed_IsRefused_NamingTheSettingAndValue(string section, string setting, string value)
    {
        var message = Refusal(Policy(section));

        Assert.Contains(setting, message);
        Assert.Contains(value, message);
    }

    // a rule written in the list would be lost with it, and a name without its brackets trusts nothing: the message says what the list takes.
    [TestMethod]
    [DataRow("\"TrustedLibraries\": \"mylib\"", "\"mylib\"", DisplayName = "a text")]
    [DataRow("\"TrustedLibraries\": [ \"mylib\", 5 ]", "[ \"mylib\", 5 ]", DisplayName = "a number in the list")]
    [DataRow("""
        "TrustedLibraries": { "mylib": { "Mode": "Allow" }, "kernel32": { "Mode": "Block" } }
        """, """{ "mylib": { "Mode": "Allow" }, "kernel32": { "Mode": "Block" } }""", DisplayName = "rules")]
    [DataRow("""
        "TrustedLibraries": [ "mylib", { "kernel32": { "Mode": "Block" } } ]
        """, """[ "mylib", { "kernel32": { "Mode": "Block" } } ]""", DisplayName = "a rule in the list")]
    [DataRow("\"TrustedLibraries:kernel32:Mode\": \"Block\"", """{ "kernel32": ... }""", DisplayName = "a rule as one name")]
    public void TrustedLibrariesThatAreNoListOfNames_AreRefused_NamingTheListAndWhatItTakes(string trusted, string written)
    {
        var path = string.Empty;

        var refusal = Assert.ThrowsExactly<InvalidDataException>(
            () => Read(Policy($$"""{ "LibraryImports": { {{trusted}} } }"""), out _, out path));

        Assert.AreEqual(string.Format(Exceptions.PolicyFile_NotAList, path, $"{Key}:LibraryImports:TrustedLibraries", written), refusal.Message);
    }

    [TestMethod]
    [DataRow("""{ "ExecutionPolicy": { "Network": { "Mode": "Block" } } }""", "ExecutionPolicy", Key, DisplayName = "the policy at the root")]
    [DataRow("""{ "Configuration": { "ExecutionPolicy": { "Network": { "Mode": "Block" } } } }""", "Configuration:ExecutionPolicy", Key,
        DisplayName = "the policy under Configuration")]
    [DataRow("""{ "Configuration:ExecutionPolicy:Network:Mode": "Block" }""", "Configuration:ExecutionPolicy", Key, DisplayName = "the same, as one name")]
    [DataRow("""{ "Configuration": { "Environment": { "LibraryImports": { "Mode": "Block" } } } }""", "Environment:LibraryImports",
        Key + ":LibraryImports", DisplayName = "a category beside the policy")]
    [DataRow("""{ "Configuration": { "Environment": { "Environment": { "Mode": "Block" } } } }""", "Configuration:Environment:Environment",
        Key + ":Environment", DisplayName = "the Environment category beside the policy")]
    [DataRow("""{ "Environment": { "Mode": "Block" } }""", "Environment:Mode", Key, DisplayName = "the Environment category at the root")]
    [DataRow("""{ "Configuration": { "AllowDllImports": false } }""", "Configuration:AllowDllImports",
        "Configuration:Environment:AllowDllImports", DisplayName = "a switch under Configuration")]
    [DataRow("""{ "AllowAutomation": false }""", "AllowAutomation", "Configuration:Environment:AllowAutomation", DisplayName = "a switch at the root")]
    [DataRow("""{ "Configuration": { "Environment": { "UntrustedFunctions": [ "kernel32!Beep" ] } } }""", "Environment:UntrustedFunctions",
        Key + ":LibraryImports:UntrustedFunctions", DisplayName = "a list of grants beside the policy")]
    [DataRow("""{ "Configuration": { "Environment.ExecutionPolicy.Network.Mode": "Block" } }""", "Configuration:Environment.ExecutionPolicy.Network.Mode",
        Key, DisplayName = "the documented dotted name")]
    [DataRow("""{ "Environment.ExecutionPolicy.Network.Mode": "Block" }""", "Environment.ExecutionPolicy.Network.Mode", Key,
        DisplayName = "the dotted name at the root")]
    [DataRow("""{ "Configuration": { "Environment.AllowDllImports": false } }""", "Configuration:Environment.AllowDllImports",
        "Configuration:Environment:AllowDllImports", DisplayName = "a switch by its dotted name")]
    [DataRow("""{ "Configuration": { "Platform": { "ExecutionPolicy": { "Network": { "Mode": "Block" } } } } }""",
        "Configuration:Platform:ExecutionPolicy", Key, DisplayName = "the policy under Platform")]
    [DataRow("""{ "Configuration": { "CLI": { "AllowAutomation": false } } }""", "Configuration:CLI:AllowAutomation",
        "Configuration:Environment:AllowAutomation", DisplayName = "a switch in a component's section")]
    [DataRow("""{ "Other": [ { "ExecutionPolicy": { "Network": { "Mode": "Block" } } } ] }""", "Other:0:ExecutionPolicy", Key,
        DisplayName = "the policy in a list")]
    [DataRow("""{ "Configuration": { "Environment": { "ExecutionPolicy": { "AllowDllImports": false } } } }""", "ExecutionPolicy:AllowDllImports",
        "Configuration:Environment:AllowDllImports", DisplayName = "a switch inside the policy")]
    [DataRow("""{ "Configuration": { "Rules": { "kernel32": { "Mode": "Block" } } } }""", "Configuration:Rules", Key,
        DisplayName = "rules with no category")]
    [DataRow("""{ "Configuration": { "Environment": { "AllowDllImports": "no" } } }""", "Environment:AllowDllImports", "true, false",
        DisplayName = "an unreadable switch")]
    [DataRow("""{ "Configuration:Environment:ExecutionPolicy:Network:Mode": "Block", """
        + """ "configuration": { "Environment": { "ExecutionPolicy": { "Network": { "Mode": "Allow" } } } } }""",
        "Network:Mode", "Network:Mode", DisplayName = "a setting of the policy written twice")]
    [DataRow("""{ "Configuration:Environment:ExecutionPolicy:LibraryImports": { "TrustedLibraries": [ "a" ], "TrustedLibraries": [ "b" ] } }""",
        "LibraryImports:TrustedLibraries", Key, DisplayName = "the trusted libraries written twice")]
    public void AFileThatCannotBeUsed_IsRefused_NamingTheSettingAndWhereItGoes(string content, string setting, string expected)
    {
        var message = Refusal(content);

        Assert.Contains(setting, message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expected, message, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    [DataRow("""{ "Configuration": { "Audit": {} } }""", DisplayName = "the audit log's section, which has the name of a rule's field")]
    [DataRow("""{ "Configuration": { "Environment": { "Configuration": "Release", "Regional": {} } } }""", DisplayName = "settings of the environment")]
    [DataRow("""{ "Configuration": { "CLI": { "Theme": "dark" }, "Diagnostics": { "Mode": "x" } } }""", DisplayName = "a component's own section")]
    [DataRow("""{ "Logging": { "LogLevel": { "Microsoft.Hosting": "Warning" } } }""", DisplayName = "a name with a dot")]
    [DataRow("""{ "Logging": {}, "Logging": {} }""", DisplayName = "an empty section written twice")]
    [DataRow("""{ "Configuration:Environment:AllowDllImports": true }""", DisplayName = "a switch, the whole path as one name")]
    [DataRow("""{ "Configuration": { "Environment": { "ExecutionPolicy": { "Automation": { "Rules": { "Lib.ExecutionPolicy": { "Mode": "Block" } } } } } } }""",
        DisplayName = "a rule's key, which names no setting")]
    public void ASettingThatIsNoKeyOfThePolicyOutOfPlace_IsNotRefused(string content) => Read(content, out _, out _);

    // a rule the policy would do without, which would leave allowed what the rule refuses.
    [TestMethod]
    [DataRow("""{ "LibraryImports": { "Rules": { "kernel32": { "Mod": "Block" } } } }""", "Rules:kernel32:Mod", DisplayName = "only a misspelt field")]
    [DataRow("""{ "LibraryImports": { "Rules": { "kernel32": { "Audit": "All", "Mod": "Block" } } } }""", "Rules:kernel32:Mod",
        DisplayName = "a misspelt field beside a field it has")]
    [DataRow("""{ "LibraryImports": { "Rules": { "kernel32": { "Rules": { "Beep": { "Mode": "Block" } } } } } }""", "Rules:kernel32:Rules",
        DisplayName = "rules of its own")]
    [DataRow("""{ "LibraryImports": { "Rules": { "C:\\Windows\\kernel32.dll": { "Mode": "Block" } } } }""", "Rules:C", DisplayName = "a drive-letter path")]
    [DataRow("""{ "LibraryImports": { "Rules": { "!Beep": { "Mode": "Block" } } } }""", "Rules:!Beep", DisplayName = "a key that names no library")]
    [DataRow("""{ "ProcessLaunch": { "Rules": { "notepad": { "Mode": "Block" } } } }""", "ProcessLaunch:Rules:notepad",
        DisplayName = "a category without such rules")]
    [DataRow("""{ "LibraryImports": { "Audit": "All", "Rules": { "kernel32": { "Mode": "Block", "Audit": "None" } } } }""", "Rules:kernel32",
        DisplayName = "a stricter mode with a lower audit level")]
    [DataRow("""{ "LibraryImports": { "TrustedLibraries": [ "mylib" ], "UntrustedFunctions": [ "!Add" ] } }""", "UntrustedFunctions:!Add",
        DisplayName = "a withdrawn trust that names no library")]
    public void ARuleThatWouldBeIgnored_WhereItRefusesMore_IsRefused_NamingIt(string section, string setting)
        => Assert.Contains($"{Key}:", Refusal(Policy(section), setting));

    // what the policy does without and is no less strict for.
    [TestMethod]
    [DataRow("""{ "LibraryImports": { "Mode": "Block", "Rules": { "kernel32": { "Mode": "Allow" } } } }""", "LessStrict",
        DisplayName = "a rule less strict than its category")]
    [DataRow("""{ "LibraryImports": { "Mode": "Block", "Rules": { "!Beep": { "Mode": "Allow" } } } }""", "BadKey",
        DisplayName = "a key that names no library, less strict than its category")]
    [DataRow("""{ "ProcessLaunch": { "Mode": "Block", "Rules": { "notepad": { "Mode": "Allow" } } } }""", "NoTargets",
        DisplayName = "a category without such rules, stricter than the rule")]
    [DataRow("""{ "LibraryImports": { "Rules": { "kernel32": { "Mode": "Block" }, "kernel32.dll": { "Mode": "Halt" } } } }""", "SameTarget",
        DisplayName = "two keys of one library")]
    [DataRow("""{ "LibraryImports": { "TrustedLibraries": [ "!Add" ] } }""", "BadKey", DisplayName = "a trusted key that names no library")]
    [DataRow("""{ "LibraryImports": { "TrustedLibraries": [ "mylib!Add" ] } }""", "TrustNeedsALibrary", DisplayName = "trust of one function")]
    [DataRow("""{ "LibraryImports": { "Mode": "Block", "TrustedLibraries": [ "mylib" ] } }""", "TrustNeverUsed", DisplayName = "trust that is never used")]
    public void ARuleThatWouldBeIgnored_WhereItAllowsMore_IsAnIssue(string section, string kind)
    {
        _ = Read(Policy(section), out var issues, out _);

        Assert.AreEqual(kind, issues.Single().Kind.ToString());
    }

    // what can't be used and restricts nothing is left out and said, naming the file and the setting, and the policy beside it applies.
    [TestMethod]
    [DataRow("""{ "Lcid": "abc" }""", ":Lcid", "abc", DisplayName = "a text for a number")]
    [DataRow("""{ "Lcid": { "a": 1 } }""", ":Lcid", "{", DisplayName = "an object for a number")]
    [DataRow("""{ "Is64Bit": "maybe" }""", ":Is64Bit", "maybe", DisplayName = "a text for a switch")]
    [DataRow("""{ "Configuration": "Final" }""", ":Configuration", "Final", DisplayName = "an unknown choice")]
    [DataRow("""{ "Regional": "fr-CA" }""", ":Regional", "fr-CA", DisplayName = "a text for a section")]
    [DataRow("""{ "Lcid": 1033, "Lcid": 1036 }""", ":Lcid", "Lcid", DisplayName = "a setting written twice")]
    [DataRow("""{ "AllowDllImports": null }""", ":AllowDllImports", "null", DisplayName = "a null switch")]
    [DataRow("""{ "Rules": {} }""", ":Rules", "Rules", DisplayName = "empty rules beside the policy")]
    [DataRow("""{ "ExecutionPolicy": { "LibraryImports": null } }""", ":ExecutionPolicy:LibraryImports", "null", DisplayName = "a null category")]
    [DataRow("""{ "ExecutionPolicy": { "LibraryImports": { "Mode": null } } }""", ":ExecutionPolicy:LibraryImports:Mode", "null",
        DisplayName = "a null mode")]
    [DataRow("""{ "ExecutionPolicy": { "Unknown": {} } }""", ":ExecutionPolicy:Unknown", "Unknown",
        DisplayName = "an unknown category with nothing in it")]
    [DataRow("""{ "ExecutionPolicy": { "LibraryImports": { "Rules": { "kernel32": {} } } } }""", ":ExecutionPolicy:LibraryImports:Rules:kernel32", "kernel32",
        DisplayName = "a rule that sets nothing")]
    [DataRow("""{ "ExecutionPolicy": { "LibraryImports": { "TrustedLibraries": {} } } }""", ":ExecutionPolicy:LibraryImports:TrustedLibraries", "{}",
        DisplayName = "an empty object for the trusted libraries")]
    public void ASettingThatRestrictsNothing_IsLeftOut_AndIsAnIssueNamingIt(string section, string setting, string value)
    {
        var policy = Read($$"""{ "Configuration": { "Environment": {{section}} }, "Configuration:Environment:ExecutionPolicy:Network:Mode": "Block" }""",
            out var issues, out var path);

        var issue = issues.Single();
        Assert.AreEqual((ExecutionPolicyIssueKind.LeftOut, $"Configuration:Environment{setting}"), (issue.Kind, issue.Key));
        Assert.Contains(path, issue.ToString());
        Assert.Contains(value, issue.ToString());
        Assert.AreEqual(ExecutionPolicy.Default with { Network = new(ExecutionPolicyMode.Block) }, policy);
    }

    // what the message says to write can be written in the file: True and False, as the settings are listed elsewhere, are not JSON.
    [TestMethod]
    [DataRow("en-US")]
    [DataRow("fr-CA")]
    public void ASwitchThatIsNoTrueOrFalse_IsLeftOut_AndTheMessageOffersThemAsJsonWritesThem(string language)
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

            _ = Read("""{ "Configuration": { "Environment": { "Is64Bit": "maybe" } } }""", out var issues, out var path);

            var wrong = string.Format(Exceptions.PolicyFile_UnknownValue, path, "Configuration:Environment:Is64Bit", "\"maybe\"", "true, false");
            Assert.AreEqual(string.Format(Exceptions.SettingsFile_LeftOut, wrong), issues.Single().ToString());
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }

    [TestMethod]
    [DataRow("""{ "Configuration": [] }""", "Configuration", DisplayName = "a list for Configuration")]
    [DataRow("""{ "ExecutionPolicy": {} }""", "ExecutionPolicy", DisplayName = "an empty policy at the root")]
    public void ASectionThatRestrictsNothing_IsLeftOut(string content, string setting)
    {
        var policy = Read(content, out var issues, out _);

        Assert.AreEqual((ExecutionPolicyIssueKind.LeftOut, setting), (issues.Single().Kind, issues.Single().Key));
        Assert.AreEqual(ExecutionPolicy.Default, policy);
    }

    // what is empty is left out alone: a restriction written at the same path, before it or after it, applies.
    [TestMethod]
    [DataRow("""{ "Network": { "Mode": "Block", "Mode": null } }""", DisplayName = "before a null")]
    [DataRow("""{ "Network": { "Mode": {}, "Mode": "Block" } }""", DisplayName = "after an empty object")]
    [DataRow("""{ "Network": { "Mode": "Block" }, "Network": null }""", DisplayName = "in a category that is written again as a null")]
    public void ARestrictionBesideSomethingEmpty_Applies(string section)
        => Assert.AreEqual(ExecutionPolicyMode.Block, Read(Policy(section), out _, out _).Network.Mode);

    // what a component could be started with before the file was checked still starts one.
    [TestMethod]
    [DataRow("""{ "Lcid": "1036" }""", DisplayName = "a number in a text")]
    [DataRow("""{ "Lcid": null }""", DisplayName = "a null")]
    [DataRow("""{ "Configuration": 1 }""", DisplayName = "a choice as a number")]
    public void AnotherSettingThatCanBeBound_IsNotRefused(string section)
        => Read($$"""{ "Configuration": { "Environment": {{section}} } }""", out _, out _);

    [TestMethod]
    [DataRow("", DisplayName = "an empty file")]
    [DataRow("{ \"Configuration\": { not json", DisplayName = "text that is not JSON")]
    [DataRow("[]", DisplayName = "a list at the root")]
    public void AFileThatIsNotAJsonObject_IsRefused(string content) => Refusal(content);

    [TestMethod]
    public void AFileThatIsNotJson_IsRefused_NamingTheLine()
    {
        var message = Refusal("{\n  \"Configuration\": {\n    \"a\": 1 \"b\": 2\n  }\n}");

        Assert.Contains("3", message[(message.IndexOf(".json", StringComparison.Ordinal) + 5)..]);
    }

    [TestMethod]
    public void AFileThatCannotBeOpened_IsRefused() => Refusal(Policy("{}"), FileShare.None);

    [TestMethod]
    [DataRow(typeof(UnauthorizedAccessException), DisplayName = "a file that may not be read")]
    [DataRow(typeof(IOException), DisplayName = "a file that cannot be read")]
    [DataRow(typeof(System.Security.SecurityException), DisplayName = "any other failure")]
    public void AFileThatCannotBeRead_IsRefused_EvenWhereItIsNotSaidToExist(Type thrown)
    {
        var files = Unreadable(thrown);

        var refusal = Assert.ThrowsExactly<InvalidDataException>(
            () => SdkExecutionPolicyOptions.ReadFromFile("platform-settings.json", files, _ => { }, out _));

        Assert.Contains("platform-settings.json", refusal.Message);
        Assert.IsInstanceOfType(refusal.InnerException, thrown);
    }

    [TestMethod]
    [DataRow(typeof(FileNotFoundException), DisplayName = "no file")]
    [DataRow(typeof(DirectoryNotFoundException), DisplayName = "no folder")]
    public void AFileThatIsNotFound_AllowsEverything(Type thrown)
    {
        var policy = SdkExecutionPolicyOptions.ReadFromFile("platform-settings.json", Unreadable(thrown), _ => { }, out var issues);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicy.Default, policy);
    }

    // a file system that throws when the file is opened as a file another program may be writing is, and which says the file is not there.
    private static IFileSystem Unreadable(Type thrown)
    {
        var files = Substitute.For<IFileSystem>();
        files.Path.IsPathRooted(Arg.Any<string>()).Returns(true);
        files.File.Exists(Arg.Any<string>()).Returns(false);
        files.FileStream.New(Arg.Any<string>(), FileMode.Open, FileAccess.Read, FileShare.ReadWrite).Throws((Exception)Activator.CreateInstance(thrown)!);
        return files;
    }

    [TestMethod]
    [DataRow("{}", DisplayName = "an empty object")]
    [DataRow("""{ "Logging": { "LogLevel": null } }""", DisplayName = "other settings only")]
    public void AFileWithNoPolicy_AllowsEverything(string content)
    {
        var policy = Read(content, out var issues, out _);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicy.Default, policy);
    }

    [TestMethod]
    public void AFileThatIsNotThere_AllowsEverything()
    {
        var files = new MockFileSystem();

        var policy = SdkExecutionPolicyOptions.ReadFromFile(files.Path.GetFullPath("/platform/platform-settings.json"), files, _ => { }, out var issues);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicy.Default, policy);
    }

    [TestMethod]
    [DataRow("""{ "Configuration:Environment:ExecutionPolicy:Network:Mode": "block" }""", DisplayName = "the whole path as one name")]
    [DataRow("""
        // comments and a trailing comma are read, as the platform reads them.
        { "configuration": { "environment": { "executionPolicy": { "network": { "mode": "Block", }, }, }, }, }
        """, DisplayName = "comments, trailing commas, any case")]
    public void APolicyWrittenAsTheConfigurationReadsIt_IsRead(string content)
    {
        var policy = Read(content, out var issues, out _);

        Assert.IsEmpty(issues);
        Assert.AreEqual(ExecutionPolicyMode.Block, policy.Network.Mode);
    }

    [TestMethod]
    public void AGrantWrittenByItsIndex_IsRead()
    {
        var policy = Read(Policy("""{ "LibraryImports:TrustedLibraries:0": "mylib" }"""), out _, out _);

        Assert.IsTrue(policy.Trusts(new ExecutionTarget("mylib", null)));
    }

    [TestMethod]
    public void ASwitchThatIsOff_BlocksItsCategory()
    {
        var policy = Read("""{ "Configuration": { "Environment": { "AllowDllImports": false } } }""", out _, out _);

        Assert.AreEqual(ExecutionPolicyMode.Block, policy.LibraryImports.Mode);
        Assert.AreEqual(ExecutionPolicyMode.Allow, policy.Automation.Mode);
    }
}
