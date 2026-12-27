using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.IO.Abstractions.TestingHelpers;
using RDCore.SDK.Forms;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Workspace.Forms;

namespace RDCore.Tests.Workspace.Forms;

/// <remarks>
/// The <c>Example*</c> fixtures are forms of rubberduck-vba/MVVM (MIT), exported by the VBE. <c>AllControls.storage</c> is
/// a form's storage written by Microsoft Forms 2.0 itself (<c>IPersistStorage.Save</c>), with every control class Microsoft
/// Forms caches, a <c>Frame</c> in a <c>Frame</c>, and a <c>MultiPage</c> with a control on each page.
/// </remarks>
[TestClass]
public sealed class FormDesignerTests
{
    private static byte[] Fixture(string fileName)
    {
        var assembly = typeof(FormDesignerTests).Assembly;
        var name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith($".Fixtures.{fileName}", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    private static string Text(string fileName) => Encoding.UTF8.GetString(Fixture(fileName));

    // the VBE's blob header: "LB", version 8, the length of the compound file that follows, then four more integers
    private static byte[] AsFrx(byte[] compoundFile)
    {
        var frx = new byte[24 + compoundFile.Length];
        frx[0] = (byte)'L';
        frx[1] = (byte)'B';
        frx[2] = 8;
        BinaryPrimitives.WriteInt32LittleEndian(frx.AsSpan(4), compoundFile.Length);
        compoundFile.CopyTo(frx, 24);
        return frx;
    }

    private const string AllControlsModule =
        "VERSION 5.00\r\n" +
        "Begin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} AllControls \r\n" +
        "   Caption         =   \"Every \"\"control\"\" it's got\"   'a quote, and an apostrophe in a string\r\n" +
        "   OleObjectBlob   =   \"AllControls.frx\":0000\r\n" +
        "   ShowModal       =   0   'False\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"AllControls\"\r\n";

    // the shape of a VB6 form: ActiveX controls listed first, nested blocks, grouped properties, a control array
    private const string VisualBasic6Module =
        "VERSION 5.00\r\n" +
        "Object = \"{831FDD16-0C5C-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCTL.OCX\"\r\n" +
        "Begin VB.Form Form1 \r\n" +
        "   Caption         =   \"Form1\"\r\n" +
        "   ClientHeight    =   3195\r\n" +
        "   StartUpPosition =   3  'Windows Default\r\n" +
        "   Begin VB.Frame Frame1 \r\n" +
        "      Caption         =   \"Frame1\"\r\n" +
        "      TabIndex        =   2\r\n" +
        "      Begin VB.CommandButton Command1 \r\n" +
        "         Caption         =   \"Command1\"\r\n" +
        "         Index           =   1\r\n" +
        "         TabIndex        =   4\r\n" +
        "      End\r\n" +
        "      Begin VB.CommandButton Command1 \r\n" +
        "         Caption         =   \"Command1\"\r\n" +
        "         Index           =   0\r\n" +
        "         TabIndex        =   3\r\n" +
        "      End\r\n" +
        "   End\r\n" +
        "   Begin MSComctlLib.ListView ListView1 \r\n" +
        "      TabIndex        =   1\r\n" +
        "      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851} \r\n" +
        "         Name            =   \"Tahoma\"\r\n" +
        "         TabIndex        =   99\r\n" +
        "      EndProperty\r\n" +
        "   End\r\n" +
        "   Begin VB.Label Label1 \r\n" +
        "      Caption         =   \"Label1\"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Form1\"\r\n";

    private static string Tree(IEnumerable<FormControlDescriptor> controls, int depth = 0)
        => string.Concat(controls.Select(control =>
            $"{new string(' ', depth * 2)}{control.Name}{(control.Index is { } index ? $"({index})" : "")} : {control.Class} [{control.TabIndex}]\n{Tree(control.Children, depth + 1)}"));

    [TestMethod]
    public void Read_UserForm_ReadsItsControlsFromTheFrx()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!;

        Assert.AreEqual(
            "AmountBox : MSForms.TextBox [0]\n" +
            "CancelButton : MSForms.CommandButton [1]\n" +
            "OkButton : MSForms.CommandButton [2]\n" +
            "BrowseButton : MSForms.CommandButton [3]\n" +
            "ValidationMessage1 : MSForms.Label [4]\n" +
            "OptionsFrame : MSForms.Frame [5]\n" +
            "  OptionButton1 : MSForms.OptionButton [0]\n" +
            "  OptionButton2 : MSForms.OptionButton [1]\n" +
            "InstructionsLabel : MSForms.Label [6]\n" +
            "TextBox1 : MSForms.TextBox [7]\n" +
            "ValidationMessage2 : MSForms.Label [8]\n" +
            "ValidationMessage3 : MSForms.Label [9]\n" +
            "ComboBox1 : MSForms.ComboBox [10]\n",
            Tree(form.Controls));
        Assert.AreEqual(13, form.AllControls().Count());
    }

    [TestMethod]
    public void Read_UserForm_ReadsItsOwnDesignerProperties()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!;

        Assert.AreEqual("ExampleView", form.Name);
        Assert.AreEqual(FormDesignerKind.MSForms, form.Kind);
        Assert.AreEqual("MSForms.UserForm", form.Class.ToString());
        Assert.AreEqual(FormDesigner.MSFormsClassId, form.Class.ClassId);
        Assert.AreEqual("ExampleView", form.Caption);
        Assert.AreEqual(1, form.StartUpPosition);
        Assert.IsNull(form.ShowModal, "ShowModal is written only when it is not its default");
        Assert.AreEqual("612", form.Properties["clientheight"], "property names compare case-insensitively");
    }

    [TestMethod]
    public void Read_UserForm_KeepsItsDesignersState_WhichTravelsWithIt()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!;

        // the compound file the .frx keeps after its 24-byte header, as Microsoft Forms loads it
        CollectionAssert.AreEqual(Fixture("ExampleView.frx")[24..], form.State.ToArray());
        CollectionAssert.AreEqual(form.State.ToArray(), FormDesigner.StateOf(Text("ExampleView.frm"), Fixture("ExampleView.frx")).ToArray());

        // the environment host has no file of the workspace: what it creates the form from is what the parse result carries to it.
        var travelled = RDCore.SDK.Platform.Protocol.PlatformJson.Deserialize<FormDescriptor>(RDCore.SDK.Platform.Protocol.PlatformJson.Serialize(form));
        CollectionAssert.AreEqual(form.State.ToArray(), travelled.State.ToArray());
    }

    [TestMethod]
    public void Read_UserFormWithoutControls_HasNone()
    {
        var form = FormDesigner.Read(Text("ExampleDynamicView.frm"), Fixture("ExampleDynamicView.frx"))!;

        Assert.AreEqual("ExampleDynamicView", form.Name);
        Assert.AreEqual(0, form.Controls.Count);
    }

    [TestMethod]
    public void Read_StorageWrittenByMSForms_ReadsEveryCachedClassAndNesting()
    {
        var form = FormDesigner.Read(AllControlsModule, AsFrx(Fixture("AllControls.storage")))!;

        // a MultiPage's own tab strip is not a control; its pages are, with their own controls
        Assert.AreEqual(
            "Caption1 : MSForms.Label [1]\n" +
            "Entry : MSForms.TextBox [2]\n" +
            "Choices : MSForms.ComboBox [3]\n" +
            "Items : MSForms.ListBox [4]\n" +
            "Toggle1 : MSForms.CheckBox [5]\n" +
            "Option1 : MSForms.OptionButton [6]\n" +
            "Switch : MSForms.ToggleButton [7]\n" +
            "Go : MSForms.CommandButton [0]\n" +
            "Tabs : MSForms.TabStrip [8]\n" +
            "Scroller : MSForms.ScrollBar [9]\n" +
            "Spinner : MSForms.SpinButton [10]\n" +
            "Picture1 : MSForms.Image [13]\n" +
            "Outer : MSForms.Frame [11]\n" +
            "  OuterEntry : MSForms.TextBox [0]\n" +
            "  Inner : MSForms.Frame [1]\n" +
            "    InnerCheck : MSForms.CheckBox [0]\n" +
            "Pages : MSForms.MultiPage [12]\n" +
            "  Page1 : MSForms.Page [1]\n" +
            "    FirstPageEntry : MSForms.TextBox [0]\n" +
            "  Page2 : MSForms.Page [2]\n" +
            "    SecondPageGo : MSForms.CommandButton [0]\n",
            Tree(form.Controls));
    }

    [TestMethod]
    public void Read_DesignerProperty_UnquotesStringsAndDropsComments()
    {
        var form = FormDesigner.Read(AllControlsModule, AsFrx(Fixture("AllControls.storage")))!;

        Assert.AreEqual("Every \"control\" it's got", form.Caption);
        Assert.AreEqual(false, form.ShowModal);
        Assert.AreEqual("\"AllControls.frx\":0000", form.Properties["OleObjectBlob"]);
    }

    // three rows, each with one True: no two of the three Boolean properties can stand for each other
    [TestMethod]
    [DataRow(true, false, false)]
    [DataRow(false, true, false)]
    [DataRow(false, false, true)]
    public void Read_FormValuesTheBlockSets_AreRead(bool rightToLeft, bool whatsThisButton, bool whatsThisHelp)
    {
        static string Written(bool value) => value ? "-1  'True" : "0   'False";

        var form = FormDesigner.Read(
            "VERSION 5.00\r\n" +
            "Begin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1 \r\n" +
            "   HelpContextID   =   7\r\n" +
            $"   RightToLeft     =   {Written(rightToLeft)}\r\n" +
            "   Tag             =   \"designed\"\r\n" +
            $"   WhatsThisButton =   {Written(whatsThisButton)}\r\n" +
            $"   WhatsThisHelp   =   {Written(whatsThisHelp)}\r\n" +
            "End\r\n")!;

        Assert.AreEqual("designed", form.Tag);
        Assert.AreEqual(7, form.HelpContextID);
        Assert.AreEqual(rightToLeft, form.RightToLeft);
        Assert.AreEqual(whatsThisButton, form.WhatsThisButton);
        Assert.AreEqual(whatsThisHelp, form.WhatsThisHelp);
    }

    [TestMethod]
    public void Read_FormValuesTheBlockDoesNotSet_AreNull()
    {
        var form = FormDesigner.Read("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1 \r\nEnd\r\n")!;

        Assert.IsNull(form.Tag);
        Assert.IsNull(form.HelpContextID);
        Assert.IsNull(form.RightToLeft);
        Assert.IsNull(form.WhatsThisButton);
        Assert.IsNull(form.WhatsThisHelp);
    }

    [TestMethod]
    [DataRow("VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"Form1\"\r\nEnd\r\n", FormDesignerKind.VisualBasic6)]
    [DataRow("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1 \r\nEnd\r\n", FormDesignerKind.MSForms)]
    [DataRow("VERSION 5.00\r\nBegin {0D452EE1-E08F-101A-852E-02608C4D0BB4} Form1 \r\nEnd\r\n", FormDesignerKind.Other)]
    [DataRow("VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption = \"Form1\"\r\n", FormDesignerKind.VisualBasic6)]
    [DataRow("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} UserForm1 \r\n   Caption = \"x\"\r\n", FormDesignerKind.MSForms)]
    public void KindOf_HeaderNamingADesigner_IsTheDesignerOfItsClass(string source, FormDesignerKind expected)
        => Assert.AreEqual(expected, FormDesigner.KindOf(source));

    [TestMethod]
    [DataRow("Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\nSub A()\r\nEnd Sub\r\n")]
    [DataRow(null)]
    public void KindOf_SourceWithNoDesigner_IsNone(string? source)
        => Assert.IsNull(FormDesigner.KindOf(source));

    [TestMethod]
    public void CompanionOf_UserForm_IsItsOleObjectBlob()
    {
        Assert.AreEqual(new FormDesignerReference("ExampleView.frx", 0), FormDesigner.CompanionOf(Text("ExampleView.frm")));
        Assert.AreEqual(
            new FormDesignerReference("Other.frx", 0x1A2B),
            FormDesigner.CompanionOf(AllControlsModule.Replace("\"AllControls.frx\":0000", "\"Other.frx\":1A2B")));
    }

    [TestMethod]
    public void CompanionPathOf_IsTheFileTheModuleNames_BesideIt()
    {
        var folder = Path.Combine(Path.GetTempPath(), "rdcore-forms");

        Assert.AreEqual(Path.Combine(folder, "ExampleView.frx"), FormDesigner.CompanionPathOf(Path.Combine(folder, "Renamed.frm"), Text("ExampleView.frm")));
        Assert.IsNull(FormDesigner.CompanionPathOf(Path.Combine(folder, "Form1.frm"), VisualBasic6Module), "a module that names none");
        Assert.IsNull(FormDesigner.CompanionPathOf(Path.Combine(folder, "Module1.bas"), "Attribute VB_Name = \"Module1\"\r\n"), "a module that is not a form");
    }

    [TestMethod]
    [DataRow("C:\\x.frx", DisplayName = "a drive-rooted name")]
    [DataRow("\\x.frx", DisplayName = "a backslash-rooted name")]
    [DataRow("/x.frx", DisplayName = "a slash-rooted name")]
    [DataRow("a\0b.frx", DisplayName = "a name with a NUL")]
    [DataRow("..\\x.frx", DisplayName = "a name with a .. segment")]
    [DataRow("sub/../../x.frx", DisplayName = "a name that climbs out")]
    public void CompanionPathOf_AndReadCompanion_RefuseAName_ThatLeavesTheModulesFolder(string cited)
    {
        var source = Text("ExampleView.frm").Replace("\"ExampleView.frx\":0000", "\"" + cited + "\":0000");
        var (fileSystem, modulePath) = Workspace(source, new MockFileData(Fixture("ExampleView.frx")));

        Assert.IsNull(FormDesigner.CompanionPathOf(modulePath, source));
        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, source, out var problem);
        Assert.IsNull(problem);
        Assert.IsTrue(companion.IsEmpty);
    }

    [TestMethod]
    [DataRow(".frm", ".frx")]
    [DataRow(".CTL", ".ctx")]
    [DataRow(".dsr", ".dsx")]
    [DataRow(".pag", ".pgx")]
    [DataRow(".dob", ".dox")]
    public void CompanionExtensions_AreTheBinaryFilesOfEachDesigner(string designer, string companion)
        => Assert.AreEqual(companion, FormDesigner.CompanionExtensions[designer]);

    [TestMethod]
    public void CompanionOf_VisualBasic6FormThatCitesNoFrx_IsNone()
        => Assert.IsNull(FormDesigner.CompanionOf(VisualBasic6Module));

    // a picture of the form's, and one in a grouped property of a control's, the way an ImageList's images are written
    private static readonly string VisualBasic6ModuleWithPictures = VisualBasic6Module
        .Replace(
            "         Name            =   \"Tahoma\"\r\n",
            "         Name            =   \"Tahoma\"\r\n         Picture         =   \"My \"\"Form\"\".frx\":0024\r\n")
        .Replace(
            "   StartUpPosition =   3  'Windows Default\r\n",
            "   StartUpPosition =   3  'Windows Default\r\n   Icon            =   \"Form1.frx\":0000\r\n");

    [TestMethod]
    [DataRow(true, "Form1.frx")]
    [DataRow(false, "My \"Form\".frx")]
    public void CompanionOf_VisualBasic6Form_IsTheWholeFileItsFirstCitingPropertyNames(bool formCites, string expected)
    {
        var source = formCites ? VisualBasic6ModuleWithPictures : VisualBasic6ModuleWithPictures.Replace("   Icon            =   \"Form1.frx\":0000\r\n", "");

        Assert.AreEqual(new FormDesignerReference(expected, 0), FormDesigner.CompanionOf(source));
    }

    // VB6 writes a long text's citation with a dollar sign, and a picture's without one
    private static readonly string VisualBasic6ModuleWithALongText = VisualBasic6Module.Replace(
        "      Caption         =   \"Label1\"\r\n", "      Caption         =   $\"ExampleView.frx\":0000\r\n");

    [TestMethod]
    public void VisualBasic6Form_WhoseOnlyCitationIsOfALongText_HasItsFrx_WhichTravelsWithItsText()
    {
        byte[] frx = [3, 0, 0, 0, (byte)'a', (byte)'b', (byte)'c'];
        var (fileSystem, modulePath) = Workspace(VisualBasic6ModuleWithALongText, new MockFileData(frx));

        Assert.AreEqual(new FormDesignerReference("ExampleView.frx", 0), FormDesigner.CompanionOf(VisualBasic6ModuleWithALongText));
        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, VisualBasic6ModuleWithALongText, out var problem);
        Assert.IsNull(problem);
        CollectionAssert.AreEqual(frx, companion.ToArray());
        var form = FormDesigner.Read(VisualBasic6ModuleWithALongText, companion)!;
        CollectionAssert.AreEqual(frx, form.State.ToArray());
        StringAssert.Contains(form.DesignerText!,
            "$\"ExampleView.frx\":0000");
    }

    [TestMethod]
    [DataRow("$\"Long.frx\":0000", "\"Picture.frx\":0000", "Long.frx", DisplayName = "a long text first")]
    [DataRow("\"Picture.frx\":0000", "$\"Long.frx\":0000", "Picture.frx", DisplayName = "a picture first")]
    public void CompanionOf_VisualBasic6FormWithBothKindsOfCitation_IsTheFileTheFirstOneNames(string first, string second, string expected)
    {
        var source = VisualBasic6Module
            .Replace("   ClientHeight    =   3195\r\n", $"   Tag             =   {first}\r\n")
            .Replace("      Caption         =   \"Label1\"\r\n", $"      Caption         =   {second}\r\n");

        Assert.AreEqual(new FormDesignerReference(expected, 0), FormDesigner.CompanionOf(source));
    }

    [TestMethod]
    public void Read_VisualBasic6Form_KeepsItsDesignersTextAndItsWholeFrx_WhichTravelWithIt()
    {
        byte[] frx = [1, 2, 3, 4, 5];
        var form = FormDesigner.Read(VisualBasic6ModuleWithPictures, frx)!;

        var designer = VisualBasic6ModuleWithPictures[..(VisualBasic6ModuleWithPictures.IndexOf("Attribute", StringComparison.Ordinal))];
        Assert.AreEqual(designer, form.DesignerText);
        Assert.IsTrue(form.DesignerText!.EndsWith("End\r\n", StringComparison.Ordinal));
        CollectionAssert.AreEqual(frx, form.State.ToArray());
        CollectionAssert.AreEqual(frx, FormDesigner.StateOf(VisualBasic6ModuleWithPictures, frx).ToArray());

        // the environment host has no file of the workspace: what it creates the form from is what the parse result carries to it.
        var travelled = RDCore.SDK.Platform.Protocol.PlatformJson.Deserialize<FormDescriptor>(RDCore.SDK.Platform.Protocol.PlatformJson.Serialize(form));
        Assert.AreEqual(form.DesignerText, travelled.DesignerText);
        CollectionAssert.AreEqual(frx, travelled.State.ToArray());
    }

    [TestMethod]
    [DataRow("\r\n")]
    [DataRow("\n")]
    [DataRow("")]
    public void Read_VisualBasic6Form_DesignersText_EndsWithItsEndLine_WhateverFollows(string ending)
    {
        var source = VisualBasic6Module.Replace("\r\n", "\n")[..^("Attribute VB_Name = \"Form1\"\n".Length + 1)] + ending;

        var form = FormDesigner.Read(source)!;

        Assert.AreEqual(source, form.DesignerText);
    }

    [TestMethod]
    public void Read_VisualBasic6FormWithoutItsFrx_HasNoState_AndAUserFormsDescriptorHasNoDesignersText()
    {
        Assert.IsTrue(FormDesigner.Read(VisualBasic6ModuleWithPictures)!.State.IsEmpty);
        Assert.IsTrue(FormDesigner.Read(VisualBasic6Module, new byte[] { 9 })!.State.IsEmpty);
        Assert.IsNull(FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!.DesignerText);
    }

    [TestMethod]
    public void Read_VisualBasic6Form_ReadsItsControlsFromItsText()
    {
        var form = FormDesigner.Read(VisualBasic6Module)!;

        Assert.AreEqual("Form1", form.Name);
        Assert.AreEqual(FormDesignerKind.VisualBasic6, form.Kind);
        Assert.AreEqual("VB.Form", form.Class.ToString());
        Assert.AreEqual(3, form.StartUpPosition);
        Assert.AreEqual(
            "Frame1 : VB.Frame [2]\n" +
            "  Command1(1) : VB.CommandButton [4]\n" +
            "  Command1(0) : VB.CommandButton [3]\n" +
            "ListView1 : MSComctlLib.ListView [1]\n" +
            "Label1 : VB.Label []\n",
            Tree(form.Controls));
    }

    // names with accents, of the form, a container, a control in it, a control's library and a control's own property, and one with a symbol
    private const string AccentedModule =
        "VERSION 5.00\r\n" +
        "Begin VB.Form Étang \r\n" +
        "   Begin VB.Frame fraDonnées \r\n" +
        "      Begin VB.CommandButton cmdÉtat \r\n" +
        "         TabIndex        =   1\r\n" +
        "      End\r\n" +
        "   End\r\n" +
        "   Begin Étude.Côté côté1 \r\n" +
        "      Légende         =   \"cmdÉtat\"\r\n" +
        "      Icône           =   \"Étang.frx\":0000\r\n" +
        "   End\r\n" +
        "   Begin VB.Label lblN° \r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Étang\"\r\n";

    [TestMethod]
    public void Read_VisualBasic6Form_NamedWithAccents_HasEachControl_AndItsWholeTextAndFrx()
    {
        byte[] frx = [1, 2, 3];
        var form = FormDesigner.Read(AccentedModule, frx)!;

        Assert.AreEqual("Étang", form.Name);
        Assert.AreEqual(
            "fraDonnées : VB.Frame []\n" +
            "  cmdÉtat : VB.CommandButton [1]\n" +
            "côté1 : Étude.Côté []\n" +
            "lblN° : VB.Label []\n",
            Tree(form.Controls));
        Assert.AreEqual(AccentedModule[..AccentedModule.IndexOf("Attribute", StringComparison.Ordinal)], form.DesignerText);
        Assert.AreEqual(new FormDesignerReference("Étang.frx", 0), FormDesigner.CompanionOf(AccentedModule));
        CollectionAssert.AreEqual(frx, form.State.ToArray());
    }

    [TestMethod]
    public void ANameWithAnAccent_IsFoundWhateverItsCase()
    {
        Assert.AreEqual("3:29-36", NameRanges(AccentedModule, "CMDéTAT"));
        var naming = FormDesigner.PropertiesNaming(AccentedModule, "cmdétat").Single();
        Assert.AreEqual(("côté1", "Légende"), (naming.Owner, naming.Property));
    }

    [TestMethod]
    public void Read_UserForm_NamedWithAccents_ReadsItsControlsFromItsFrx()
    {
        var source = Text("ExampleView.frm").Replace("} ExampleView", "} Étang", StringComparison.Ordinal);
        var frx = MSFormsWriter.RenameControl(Fixture("ExampleView.frx"), "OkButton", "cmdÉtat");

        var form = FormDesigner.Read(source, frx)!;

        Assert.AreEqual(("Étang", FormDesignerKind.MSForms), (form.Name, form.Kind));
        CollectionAssert.Contains(form.Controls.Select(control => control.Name).ToArray(), "cmdÉtat");
    }

    // the name on each line the control is named on, as "line:start-end", zero-based
    private static string NameRanges(string? source, string name)
        => string.Join(", ", FormDesigner.ControlNameRangesOf(source, name).Select(range => $"{range.Start.Line}:{range.Start.Character}-{range.End.Character}"));

    [TestMethod]
    [DataRow("Label1", "27:18-24",DisplayName = "a control")]
    [DataRow("command1", "9:29-37, 14:29-37", DisplayName = "every element of a control array, in a container, whatever the case")]
    [DataRow("Frame1", "6:18-24", DisplayName = "a container")]
    [DataRow("Tahoma", "", DisplayName = "a grouped property's value names no control")]
    [DataRow("Form1", "", DisplayName = "the form names no control")]
    public void ControlNameRangesOf_VisualBasic6Form_IsTheNameOnEachBeginLineOfTheControl(string name, string expected)
    {
        Assert.AreEqual(expected, NameRanges(VisualBasic6Module, name));
        Assert.AreEqual(expected, NameRanges(VisualBasic6Module.Replace("\r\n", "\n"), name));

        // a carriage return alone ends a line, as the client that edits the name counts lines.
        Assert.AreEqual(expected, NameRanges(VisualBasic6Module.Replace("\r\n", "\r"), name));
    }

    [TestMethod]
    public void ControlNameRangesOf_NameOnItsLine_IsTheControlsName()
    {
        var lines = VisualBasic6Module.Split("\r\n");

        foreach (var range in FormDesigner.ControlNameRangesOf(VisualBasic6Module, "Command1"))
        {
            Assert.AreEqual("Command1", lines[range.Start.Line][range.Start.Character..range.End.Character]);
        }
    }

    [TestMethod]
    public void ControlNameRangesOf_UserForm_IsNone_ItsControlsNamesAreInItsFrx()
        => Assert.AreEqual(0, FormDesigner.ControlNameRangesOf(Text("ExampleView.frm"), "SomeTextBox").Count);

    [TestMethod]
    [DataRow(null)]
    [DataRow("Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\n")]
    public void ControlNameRangesOf_NotAFormModule_IsNone(string? source)
        => Assert.AreEqual(0, FormDesigner.ControlNameRangesOf(source, "Label1").Count);

    // a control another one names (an UpDown's buddy), its own Caption that is its name, and a grouped property's value that is too
    private const string BuddyModule =
        "VERSION 5.00\r\n" +
        "Object = \"{86CF1D34-0C5F-11D2-A9FC-0000F8754DA1}#2.0#0\"; \"MSCOMCT2.OCX\"\r\n" +
        "Begin VB.Form Form1 \r\n" +
        "   Caption         =   \"Form1\"\r\n" +
        "   Begin MSComCtl2.UpDown UpDown1 \r\n" +
        "      BuddyControl    =   \"Text1\"\r\n" +
        "      BeginProperty Font {0BE35203-8F91-11CE-9DE3-00AA004BB851} \r\n" +
        "         Name            =   \"Text1\"\r\n" +
        "      EndProperty\r\n" +
        "   End\r\n" +
        "   Begin VB.TextBox Text1 \r\n" +
        "      Text            =   \"Text1\"\r\n" +
        "      Tag             =   \"text1 \"\r\n" +
        "   End\r\n" +
        "End\r\n" +
        "Attribute VB_Name = \"Form1\"\r\n";

    [TestMethod]
    public void PropertiesNaming_IsEveryStringPropertyOfAnotherControl_WhoseWholeValueIsTheName()
    {
        var naming = FormDesigner.PropertiesNaming(BuddyModule, "TEXT1").Single();

        Assert.AreEqual("UpDown1", naming.Owner);
        Assert.AreEqual("BuddyControl", naming.Property);
        Assert.AreEqual("Text1", BuddyModule.Split("\r\n")[naming.Range.Start.Line][naming.Range.Start.Character..naming.Range.End.Character]);
    }

    [TestMethod]
    public void PropertiesNaming_UserFormOrNoForm_IsNone()
    {
        Assert.AreEqual(0, FormDesigner.PropertiesNaming(Text("ExampleView.frm"), "SomeTextBox").Count);
        Assert.AreEqual(0, FormDesigner.PropertiesNaming("Attribute VB_Name = \"Module1\"\r\n", "Text1").Count);
    }

    [TestMethod]
    public void FormNameRangeOf_IsTheNameOnTheFormsOwnBeginLine_WhicheverDesignerWroteIt()
    {
        Assert.AreEqual(new SourceRange(new SourcePosition(2, 14), new SourcePosition(2, 19)), FormDesigner.FormNameRangeOf(VisualBasic6Module));
        Assert.AreEqual(new SourceRange(new SourcePosition(1, 45), new SourcePosition(1, 56)), FormDesigner.FormNameRangeOf(AllControlsModule));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Class1\"\r\n")]
    public void FormNameRangeOf_NotAFormModule_IsNull(string? source)
        => Assert.IsNull(FormDesigner.FormNameRangeOf(source));

    [TestMethod]
    public void Read_OtherDesigner_IsNamedByItsClassId()
    {
        var form = FormDesigner.Read("VERSION 5.00\r\nBegin {78E93846-85FD-11D0-8487-00A0C90DC8A9} DataReport1 \r\nEnd\r\n")!;

        Assert.AreEqual(FormDesignerKind.Other, form.Kind);
        Assert.AreEqual(new Guid("78E93846-85FD-11D0-8487-00A0C90DC8A9"), form.Class.ClassId);
        Assert.AreEqual("{78E93846-85FD-11D0-8487-00A0C90DC8A9}", form.Class.ToString());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("Attribute VB_Name = \"Module1\"\r\nOption Explicit\r\n")]
    [DataRow("VERSION 1.0 CLASS\r\nBEGIN\r\n  MultiUse = -1  'True\r\nEND\r\nAttribute VB_Name = \"Class1\"\r\n")]
    public void Read_NotAFormModule_IsNull(string? source)
    {
        Assert.IsNull(FormDesigner.Read(source));
        Assert.IsNull(FormDesigner.CompanionOf(source));
    }

    [TestMethod]
    public void Read_FormModuleWithLineFeedEndings_ReadsTheSame()
    {
        // a checkout on Linux normalizes the VBE's CRLF to LF
        var crlf = FormDesigner.Read(VisualBasic6Module)!;
        var lf = FormDesigner.Read(VisualBasic6Module.Replace("\r\n", "\n"))!;

        Assert.AreEqual(Tree(crlf.Controls), Tree(lf.Controls));
        Assert.AreEqual(crlf.Caption, lf.Caption);
    }

    private static FormDesignerFormatProblem ProblemOf(Action read)
        => Assert.ThrowsExactly<FormDesignerFormatException>(read).Problem;

    [TestMethod]
    public void Read_UnterminatedBlock_Throws()
        => Assert.AreEqual(
            FormDesignerFormatProblem.UnterminatedBlock,
            ProblemOf(() => FormDesigner.Read("VERSION 5.00\r\nBegin VB.Form Form1\r\n   Begin VB.Label Label1\r\n   End\r\n")));

    [TestMethod]
    public void Read_UserFormWithoutItsFrx_Throws()
        => Assert.AreEqual(FormDesignerFormatProblem.MissingCompanion, ProblemOf(() => FormDesigner.Read(Text("ExampleView.frm"))));

    [TestMethod]
    public void Read_BlobOffsetPastTheFrx_Throws()
        => Assert.AreEqual(
            FormDesignerFormatProblem.BlobOutOfRange,
            ProblemOf(() => FormDesigner.Read(Text("ExampleView.frm").Replace(".frx\":0000", ".frx\":FFFF"), Fixture("ExampleView.frx"))));

    [TestMethod]
    public void Read_BlobLengthPastTheFrx_Throws()
    {
        var frx = Fixture("ExampleView.frx");
        BinaryPrimitives.WriteInt32LittleEndian(frx.AsSpan(4), frx.Length);

        Assert.AreEqual(FormDesignerFormatProblem.BlobOutOfRange, ProblemOf(() => FormDesigner.Read(Text("ExampleView.frm"), frx)));
    }

    [TestMethod]
    public void Read_BlobThatIsNotACompoundFile_Throws()
        => Assert.AreEqual(
            FormDesignerFormatProblem.NotACompoundFile,
            ProblemOf(() => FormDesigner.Read(AllControlsModule, AsFrx(new byte[1024]))));

    [TestMethod]
    public void Read_CompoundFileWithACycleInItsChains_Throws()
    {
        // point the directory's first sector's FAT entry back at itself: a chain that never ends
        var storage = Fixture("AllControls.storage");
        var sectorSize = 1 << BinaryPrimitives.ReadUInt16LittleEndian(storage.AsSpan(30));
        var directorySector = BinaryPrimitives.ReadInt32LittleEndian(storage.AsSpan(48));
        var firstFatSector = BinaryPrimitives.ReadInt32LittleEndian(storage.AsSpan(76));
        BinaryPrimitives.WriteInt32LittleEndian(storage.AsSpan((firstFatSector + 1) * sectorSize + directorySector * 4), directorySector);

        Assert.AreEqual(FormDesignerFormatProblem.CorruptCompoundFile, ProblemOf(() => FormDesigner.Read(AllControlsModule, AsFrx(storage))));
    }

    private static byte[] FormStreamOf(byte[] storage)
    {
        var file = CompoundFile.Open(storage);
        return file.Read(file.Find(file.Root, "f")!);
    }

    // the storage with bytes of its root form stream changed in place: each 64 bytes of the stream are a mini sector,
    // which is contiguous in the file, so the mini sector holding the offset is patched where it is found
    private static byte[] WithFormStreamPatched(int offset, Func<byte, byte> patch)
    {
        var storage = Fixture("AllControls.storage");
        var start = offset / 64 * 64;
        var sector = FormStreamOf(storage)[start..(start + 64)];
        var at = storage.AsSpan().IndexOf(sector);
        storage[at + offset - start] = patch(storage[at + offset - start]);
        return storage;
    }

    [TestMethod]
    public void FormStream_Truncated_Throws()
    {
        // a cbForm past the stream's end
        var storage = WithFormStreamPatched(3, _ => 0xFF);

        Assert.AreEqual(FormDesignerFormatProblem.Truncated, ProblemOf(() => FormDesigner.Read(AllControlsModule, AsFrx(storage))));
    }

    [TestMethod]
    public void FormStream_UnknownVersion_Throws()
    {
        var storage = WithFormStreamPatched(1, _ => 5);

        Assert.AreEqual(FormDesignerFormatProblem.UnsupportedVersion, ProblemOf(() => FormDesigner.Read(AllControlsModule, AsFrx(storage))));
    }

    [TestMethod]
    public void ObjectStreamProblem_IsTheFormDesignersOwn_WithTheReadersExceptionInside()
    {
        // the first site's ObjectStreamSize (28, the Label's) one byte larger: the sites no longer add up to o's length
        var storage = WithFormStreamPatched(0x5E, size =>
        {
            Assert.AreEqual(28, size);
            return (byte)(size + 1);
        });

        var exception = Assert.ThrowsExactly<FormDesignerFormatException>(() => FormDesigner.Read(AllControlsModule, AsFrx(storage)));

        Assert.AreEqual(FormDesignerFormatProblem.InvalidObjectStream, exception.Problem);
        Assert.AreEqual(MSFormsFormatProblem.InvalidObjectStream, Assert.IsInstanceOfType<MSFormsFormatException>(exception.InnerException).Problem);
    }

    [TestMethod]
    public void Exception_Message_IsLocalized()
    {
        var exception = new FormDesignerFormatException(FormDesignerFormatProblem.MissingFormStream);

        Assert.IsFalse(string.IsNullOrWhiteSpace(exception.Message));
        Assert.AreEqual(FormDesignerFormatProblem.MissingFormStream, exception.Problem);
    }

    [TestMethod]
    [DataRow("VB.UserControl", "VB.UserControl")]
    [DataRow("VB.PropertyPage", "VB.PropertyPage")]
    [DataRow("VB.UserDocument", "VB.UserDocument")]
    [DataRow("VB.Form", null)]
    [DataRow("VB.MDIForm", null)]
    public void BaseClass_OfAVisualBasic6Root_IsItsClass_OnlyForAUserControlAPropertyPageOrAUserDocument(string root, string? expected)
    {
        var form = FormDesigner.Read($"VERSION 5.00\r\nBegin {root} Root1 \r\nEnd\r\nAttribute VB_Name = \"Root1\"\r\n")!;

        Assert.AreEqual(expected, form.BaseClass?.ToString());
    }

    [TestMethod]
    public void BaseClass_OfAUserForm_IsNone()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!;

        Assert.IsNull(form.BaseClass);
    }

    // a VB6 form's designer block, which needs no companion file, with the client area's properties the row gives.
    private static FormDescriptor FormWith(string clientProperties)
        => FormDesigner.Read("VERSION 5.00\r\nBegin VB.Form Form1 \r\n   Caption         =   \"Form1\"\r\n" + clientProperties + "End\r\nAttribute VB_Name = \"Form1\"\r\n")!;

    [TestMethod]
    public void ClientArea_IsTheDesignerBlocksTwips_InPoints()
    {
        var form = FormWith("   ClientHeight    =   3000\r\n   ClientLeft      =   45\r\n   ClientTop       =   375\r\n   ClientWidth     =   4000\r\n");

        Assert.AreEqual(2.25, form.ClientLeft);
        Assert.AreEqual(18.75, form.ClientTop);
        Assert.AreEqual(200, form.ClientWidth);
        Assert.AreEqual(150, form.ClientHeight);
    }

    [TestMethod]
    public void ClientArea_ThatTheDesignerBlockDoesNotSet_IsNull()
    {
        var form = FormWith(string.Empty);

        Assert.IsNull(form.ClientLeft);
        Assert.IsNull(form.ClientTop);
        Assert.IsNull(form.ClientWidth);
        Assert.IsNull(form.ClientHeight);
    }

    [TestMethod]
    public void ClientArea_ThatIsNotANumber_IsNull()
        => Assert.IsNull(FormWith("   ClientWidth     =   abc\r\n").ClientWidth);

    [TestMethod]
    public void ClientArea_IsReadTheSameInEveryLocale()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-CA");
        try
        {
            Assert.AreEqual(2.275, FormWith("   ClientLeft      =   45.5\r\n").ClientLeft);
            Assert.IsNull(FormWith("   ClientLeft      =   45,5\r\n").ClientLeft, "a designer block writes no decimal comma");
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // a workspace folder with the form module, and its companion file beside it unless the row leaves it out.
    private static (MockFileSystem FileSystem, string ModulePath) Workspace(string source, MockFileData? companion)
    {
        var modulePath = MockUnixSupport.Path(@"C:\work\forms\ExampleView.frm");
        var files = new Dictionary<string, MockFileData> { [modulePath] = new(source) };
        if (companion is not null)
        {
            files[MockUnixSupport.Path(@"C:\work\forms\ExampleView.frx")] = companion;
        }

        return (new MockFileSystem(files), modulePath);
    }

    [TestMethod]
    public void ReadCompanion_OfAUserForm_IsTheFileItNamesBesideIt()
    {
        var frx = Fixture("ExampleView.frx");
        var (fileSystem, modulePath) = Workspace(Text("ExampleView.frm"), new MockFileData(frx));

        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, Text("ExampleView.frm"), out var problem);

        Assert.IsNull(problem);
        CollectionAssert.AreEqual(frx, companion.ToArray());
    }

    [TestMethod]
    [DataRow("Attribute VB_Name = \"Module1\"\r\n", DisplayName = "not a form module")]
    [DataRow("VERSION 5.00\r\nBegin {C62A69F0-16DC-11CE-9E98-00AA00574A4F} ExampleView \r\n   Caption = \"ExampleView\"\r\nEnd\r\n", DisplayName = "a UserForm with no OleObjectBlob")]
    public void ReadCompanion_OfAModuleThatNamesNone_IsEmpty_WithNoProblem(string source)
    {
        var (fileSystem, modulePath) = Workspace(source, new MockFileData(Fixture("ExampleView.frx")));

        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, source, out var problem);

        Assert.IsNull(problem);
        Assert.IsTrue(companion.IsEmpty);
    }

    [TestMethod]
    public void ReadCompanion_ThatIsNotThere_IsEmpty_WithNoProblem()
    {
        var (fileSystem, modulePath) = Workspace(Text("ExampleView.frm"), companion: null);

        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, Text("ExampleView.frm"), out var problem);

        Assert.IsNull(problem);
        Assert.IsTrue(companion.IsEmpty);
    }

    [TestMethod]
    public void ReadCompanion_ThatCannotBeRead_IsEmpty_WithTheProblem()
    {
        var (fileSystem, modulePath) = Workspace(Text("ExampleView.frm"), new MockFileData(Fixture("ExampleView.frx")) { AllowedFileShare = FileShare.None });

        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, Text("ExampleView.frm"), out var problem);

        Assert.IsInstanceOfType<IOException>(problem);
        Assert.IsTrue(companion.IsEmpty);
    }

    [TestMethod]
    public void ReadCompanion_OfAnUnterminatedDesignerBlock_IsEmpty_WithTheProblem()
    {
        const string source = "VERSION 5.00\r\nBegin VB.Form Form1\r\n   Picture = \"ExampleView.frx\":0000\r\n";
        var (fileSystem, modulePath) = Workspace(source, new MockFileData(Fixture("ExampleView.frx")));

        var companion = FormDesigner.ReadCompanion(fileSystem, modulePath, source, out var problem);

        Assert.AreEqual(FormDesignerFormatProblem.UnterminatedBlock, Assert.IsInstanceOfType<FormDesignerFormatException>(problem).Problem);
        Assert.IsTrue(companion.IsEmpty);
    }

    [TestMethod]
    public void Read_WithTheProblem_OfAReadableForm_IsWhatReadDeclares()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"), out var problem);

        Assert.IsNull(problem);
        Assert.AreEqual(Tree(FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!.Controls), Tree(form!.Controls));
    }

    [TestMethod]
    public void Read_WithTheProblem_OfAUserFormWithoutItsFrx_IsTheFormWithNoControls_WithTheProblem()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), ReadOnlyMemory<byte>.Empty, out var problem);

        Assert.AreEqual(FormDesignerFormatProblem.MissingCompanion, problem?.Problem);
        AssertFormWithoutState(form);
    }

    [TestMethod]
    public void Read_WithTheProblem_OfABlobPastTheFrx_IsTheFormWithNoControls_WithTheProblem()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm").Replace(".frx\":0000", ".frx\":FFFF"), Fixture("ExampleView.frx"), out var problem);

        Assert.AreEqual(FormDesignerFormatProblem.BlobOutOfRange, problem?.Problem);
        AssertFormWithoutState(form);
    }

    [TestMethod]
    public void Read_WithTheProblem_OfACorruptCompoundFile_IsTheFormWithNoControls_WithTheProblem()
    {
        var form = FormDesigner.Read(Text("ExampleView.frm"), AsFrx(new byte[1024]), out var problem);

        Assert.AreEqual(FormDesignerFormatProblem.NotACompoundFile, problem?.Problem);
        AssertFormWithoutState(form);
    }

    private static void AssertFormWithoutState(FormDescriptor? form)
    {
        Assert.IsNotNull(form);
        Assert.AreEqual("ExampleView", form.Name);
        Assert.AreEqual(FormDesignerKind.MSForms, form.Kind);
        Assert.AreEqual("MSForms.UserForm", form.Class.ToString());
        Assert.AreEqual("ExampleView", form.Caption);
        Assert.AreEqual(0, form.AllControls().Count());
        Assert.IsTrue(form.State.IsEmpty);
        Assert.IsTrue(form.IsMissingState);
    }

    [TestMethod]
    public void IsMissingState_IsFalse_WhereTheStateWasRead_OrNoneIsCited_OrTheFormKeepsNoneInAFrx()
    {
        Assert.IsFalse(FormDesigner.Read(Text("ExampleView.frm"), Fixture("ExampleView.frx"))!.IsMissingState);
        Assert.IsFalse(FormDesigner.Read(Text("ExampleView.frm").Replace("   OleObjectBlob   =   \"ExampleView.frx\":0000", string.Empty))!.IsMissingState);
        Assert.IsFalse(FormDesigner.Read(VisualBasic6ModuleWithPictures, ReadOnlyMemory<byte>.Empty, out _)!.IsMissingState);
    }

    [TestMethod]
    public void Read_WithTheProblem_OfAnUnterminatedBlock_IsNull_WithTheProblem()
    {
        var form = FormDesigner.Read("VERSION 5.00\r\nBegin VB.Form Form1\r\n   Begin VB.Label Label1\r\n   End\r\n", ReadOnlyMemory<byte>.Empty, out var problem);

        Assert.IsNull(form);
        Assert.AreEqual(FormDesignerFormatProblem.UnterminatedBlock, problem?.Problem);
    }

    [TestMethod]
    public void Read_WithTheProblem_OfAModuleThatIsNoForm_IsNull_WithNoProblem()
    {
        var form = FormDesigner.Read("Attribute VB_Name = \"Module1\"\r\n", ReadOnlyMemory<byte>.Empty, out var problem);

        Assert.IsNull(form);
        Assert.IsNull(problem);
    }
}