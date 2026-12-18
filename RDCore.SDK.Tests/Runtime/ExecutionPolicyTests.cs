using System.Reflection;
using RDCore.SDK.Runtime;
using RDCore.SDK.Runtime.Abstract.Execution;
using RDCore.SDK.Server.Configuration;

namespace RDCore.Tests.Runtime;

/// <summary>
/// The execution policy: a rule for each category of call that reaches outside the program, which the program's own code
/// (<see cref="ExecutionCategory.Workspace"/>) has none of, and which the <c>AllowDllImports</c> and <c>AllowAutomation</c> settings make stricter, never
/// weaker.
/// </summary>
[TestClass]
public sealed class ExecutionPolicyTests
{
    // every category a rule can be set for: Workspace has none.
    public static IEnumerable<object[]> RuledCategories
        => Enum.GetValues<ExecutionCategory>().Where(category => category != ExecutionCategory.Workspace).Select(category => new object[] { category });

    private static ExecutionPolicy OnlyRuling(ExecutionCategory category, ExecutionRule rule)
    {
        var options = new SdkExecutionPolicyOptions();
        var section = (SdkExecutionRuleOptions)typeof(SdkExecutionPolicyOptions).GetProperty(category.ToString())!.GetValue(options)!;
        (section.Mode, section.Audit) = (rule.Mode, rule.Audit);
        return options.ToPolicy();
    }

    // the value an unset category has, which the policy never refuses and never audits.
    [TestMethod]
    public void TheWorkspacesOwnCode_IsCategoryZero()
        => Assert.AreEqual(ExecutionCategory.Workspace, (ExecutionCategory)Enum.ToObject(typeof(ExecutionCategory), 0));

    [TestMethod]
    public void TheDefaultPolicy_AllowsEveryCategory_AndRecordsNothing()
    {
        Assert.IsTrue(ExecutionPolicy.Default.IsPassThrough);
        foreach (var category in Enum.GetValues<ExecutionCategory>())
        {
            Assert.AreEqual(ExecutionRule.PassThrough, ExecutionPolicy.Default[category], category.ToString());
        }
    }

    [TestMethod]
    [DynamicData(nameof(RuledCategories))]
    public void TheRuleOfACategory_IsTheOneSetForIt_AndNoOtherCategorysRule(ExecutionCategory category)
    {
        var rule = new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.All);

        var policy = OnlyRuling(category, rule);

        Assert.AreEqual(rule, policy[category]);
        foreach (var other in Enum.GetValues<ExecutionCategory>().Where(other => other != category))
        {
            Assert.AreEqual(ExecutionRule.PassThrough, policy[other], other.ToString());
        }
    }

    [TestMethod]
    [DynamicData(nameof(RuledCategories))]
    public void ARuleOfACategory_MakesThePolicyOneThatHasSomethingToDo(ExecutionCategory category)
        => Assert.IsFalse(OnlyRuling(category, new ExecutionRule(ExecutionPolicyMode.Allow, ExecutionAuditLevel.Refused)).IsPassThrough);

    [TestMethod]
    [DynamicData(nameof(RuledCategories))]
    public void TheStricterOfTwoPolicies_HasTheStricterModeAndAuditOfEachCategory(ExecutionCategory category)
    {
        var blocking = OnlyRuling(category, new ExecutionRule(ExecutionPolicyMode.Block, ExecutionAuditLevel.All));
        var halting = OnlyRuling(category, new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.None));

        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.All), blocking.Stricter(halting)[category]);
        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.All), halting.Stricter(blocking)[category]);
    }

    [TestMethod]
    public void TheWorkspacesOwnCode_HasNoRule_WhateverThePolicySays()
    {
        var policy = new SdkExecutionPolicyOptions
        {
            LibraryImports = new() { Mode = ExecutionPolicyMode.Halt, Audit = ExecutionAuditLevel.All },
            FileIO = new() { Mode = ExecutionPolicyMode.Block, Audit = ExecutionAuditLevel.All },
        }.ToPolicy();

        Assert.AreEqual(ExecutionRule.PassThrough, policy[ExecutionCategory.Workspace]);
    }

    [TestMethod]
    public void ACategoryThePolicyDoesNotKnow_Throws()
    {
        var unknown = (ExecutionCategory)(Enum.GetValues<ExecutionCategory>().Max(category => (int)category) + 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExecutionPolicy.Default[unknown]);
    }

    [TestMethod]
    public void APolicyThatOnlySaysWhetherFileIOIsThere_IsNotPassThrough()
    {
        var policy = new SdkExecutionPolicyOptions { FileIO = new() { Mode = ExecutionPolicyMode.Block } }.ToPolicy();

        Assert.IsFalse(policy.IsPassThrough);
    }

    [TestMethod]
    [DataRow(ExecutionAuditLevel.None, false, false)]
    [DataRow(ExecutionAuditLevel.None, true, false)]
    [DataRow(ExecutionAuditLevel.Refused, false, false)]
    [DataRow(ExecutionAuditLevel.Refused, true, true)]
    [DataRow(ExecutionAuditLevel.All, false, true)]
    [DataRow(ExecutionAuditLevel.All, true, true)]
    public void ARule_RecordsTheCallsItsAuditLevelSays(ExecutionAuditLevel audit, bool refused, bool recorded)
        => Assert.AreEqual(recorded, new ExecutionRule(ExecutionPolicyMode.Allow, audit).Records(refused));

    [TestMethod]
    [DataRow(ExecutionPolicyMode.Allow, ExecutionPolicyMode.Block, ExecutionPolicyMode.Block)]
    [DataRow(ExecutionPolicyMode.Block, ExecutionPolicyMode.Block, ExecutionPolicyMode.Block)]
    [DataRow(ExecutionPolicyMode.Halt, ExecutionPolicyMode.Block, ExecutionPolicyMode.Halt)]
    [DataRow(ExecutionPolicyMode.Block, ExecutionPolicyMode.Allow, ExecutionPolicyMode.Block)]
    public void TheStricterMode_Wins(ExecutionPolicyMode mode, ExecutionPolicyMode atLeast, ExecutionPolicyMode expected)
    {
        var rule = new ExecutionRule(mode, ExecutionAuditLevel.Refused).AtLeast(atLeast);

        Assert.AreEqual(expected, rule.Mode);
        Assert.AreEqual(ExecutionAuditLevel.Refused, rule.Audit);
    }

    [TestMethod]
    [DataRow(false, true, DisplayName = "AllowDllImports false")]
    [DataRow(true, false, DisplayName = "AllowAutomation false")]
    [DataRow(false, false, DisplayName = "both false")]
    public void ASettingThatAllowsNoCalls_BlocksItsCategory_AndKeepsItsAuditLevel(bool allowDllImports, bool allowAutomation)
    {
        var policy = new SdkExecutionPolicyOptions
        {
            LibraryImports = new() { Audit = ExecutionAuditLevel.All },
            Automation = new() { Audit = ExecutionAuditLevel.Refused },
        }.ToPolicy();

        var allowing = policy.Allowing(allowDllImports, allowAutomation);

        Assert.AreEqual(allowDllImports ? ExecutionPolicyMode.Allow : ExecutionPolicyMode.Block, allowing.LibraryImports.Mode);
        Assert.AreEqual(allowAutomation ? ExecutionPolicyMode.Allow : ExecutionPolicyMode.Block, allowing.Automation.Mode);
        Assert.AreEqual(ExecutionAuditLevel.All, allowing.LibraryImports.Audit);
        Assert.AreEqual(ExecutionAuditLevel.Refused, allowing.Automation.Audit);
    }

    [TestMethod]
    public void ASettingThatAllowsNoCalls_LeavesAHaltAsItIs()
    {
        var policy = new SdkExecutionPolicyOptions { LibraryImports = new() { Mode = ExecutionPolicyMode.Halt } }.ToPolicy();

        Assert.AreEqual(ExecutionPolicyMode.Halt, policy.Allowing(allowDllImports: false, allowAutomation: false).LibraryImports.Mode);
    }

    [TestMethod]
    public void AProfile_AppliesItsAllowSettingsOverItsPolicy()
    {
        var profile = RuntimeEnvironmentProfile.From(new SdkEnvironmentOptions
        {
            AllowDllImports = false,
            ExecutionPolicy = new()
            {
                LibraryImports = new() { Audit = ExecutionAuditLevel.Refused },
                ProcessLaunch = new() { Mode = ExecutionPolicyMode.Halt },
            },
        });

        Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Block, ExecutionAuditLevel.Refused), profile.ExecutionPolicy.LibraryImports);
        Assert.AreEqual(ExecutionPolicyMode.Halt, profile.ExecutionPolicy.ProcessLaunch.Mode);
        Assert.AreEqual(ExecutionPolicyMode.Allow, profile.ExecutionPolicy.Automation.Mode);
    }

    // every rule the policy has, FileIO's included: a rule added later is covered without a row of its own.
    private static IEnumerable<PropertyInfo> RuleProperties
        => typeof(ExecutionPolicy).GetProperties().Where(property => property.PropertyType == typeof(ExecutionRule) && property.CanWrite);

    public static IEnumerable<object[]> Rules => RuleProperties.Select(property => new object[] { property.Name });

    // one policy halts the calls and records none, the other blocks them and records all: the stricter of the two halts and records all, whichever asks,
    // and leaves every other rule as both have it.
    [TestMethod]
    [DynamicData(nameof(Rules))]
    public void TheStricterOfTwoPolicies_HasTheStricterModeAndTheFullerAudit_OfEachRule(string rule)
    {
        var property = typeof(ExecutionPolicy).GetProperty(rule)!;
        ExecutionPolicy With(ExecutionRule value)
        {
            var policy = ExecutionPolicy.Default with { };
            property.SetValue(policy, value);
            return policy;
        }

        var halting = With(new(ExecutionPolicyMode.Halt, ExecutionAuditLevel.None));
        var blocking = With(new(ExecutionPolicyMode.Block, ExecutionAuditLevel.All));

        foreach (var stricter in new[] { halting.Stricter(blocking), blocking.Stricter(halting) })
        {
            Assert.AreEqual(new ExecutionRule(ExecutionPolicyMode.Halt, ExecutionAuditLevel.All), property.GetValue(stricter));
            foreach (var other in RuleProperties.Where(other => other.Name != rule))
            {
                Assert.AreEqual(ExecutionRule.PassThrough, other.GetValue(stricter), other.Name);
            }
        }
    }

    [TestMethod]
    public void TheStricterOfAPolicyAndAPassThroughOne_IsThePolicy()
    {
        var policy = ExecutionPolicy.Default with { Registry = new(ExecutionPolicyMode.Block) };

        Assert.AreEqual(policy, policy.Stricter(ExecutionPolicy.Default));
        Assert.AreEqual(policy, ExecutionPolicy.Default.Stricter(policy));
    }

#pragma warning disable CS0618 // the obsolete switches, which read the policy
    [TestMethod]
    public void AProfilesAllowSwitches_SayWhatItsPolicyMakes()
    {
        var policy = new SdkExecutionPolicyOptions { LibraryImports = new() { Mode = ExecutionPolicyMode.Halt } }.ToPolicy();
        var profile = new RuntimeEnvironmentProfile(Is64Bit: true, 0, 1252, false, Policy: policy);

        Assert.IsFalse(profile.AllowDllImports, "its policy halts library imports");
        Assert.IsTrue(profile.AllowAutomation);
        Assert.IsFalse((profile with { AllowAutomation = false }).AllowAutomation);
        Assert.AreEqual(ExecutionPolicyMode.Block, (profile with { AllowAutomation = false }).ExecutionPolicy.Automation.Mode);
        Assert.IsFalse((profile with { AllowDllImports = true }).AllowDllImports, "a switch makes the policy stricter, never weaker");
    }
#pragma warning restore CS0618
}
