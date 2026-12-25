using OmniSharp.Extensions.LanguageServer.Protocol;
using OmniSharp.Extensions.LanguageServer.Protocol.Client.Capabilities;
using OmniSharp.Extensions.LanguageServer.Protocol.Models;
using RDCore.SDK.Client;
using RDCore.SDK.Model.Source;
using RDCore.SDK.Platform.Protocol;
using RDCore.SDK.Server.ProtocolExtensions;
using RDCore.SDK.Workspace;
using RDCore.Tests.Platform;
using System.IO.Abstractions.TestingHelpers;
using Range = OmniSharp.Extensions.LanguageServer.Protocol.Models.Range;

namespace RDCore.Tests.Server;

/// <summary>
/// A WorkspaceEdit as a client can apply it (LSP 3.17 §WorkspaceEdit): documentChanges to a client that said it takes them, and the same edits as changes to
/// any other - which reads changes alone; change annotations to a client that takes them; and an edit the client can't apply at all refused, with why.
/// </summary>
[TestClass]
public sealed class WorkspaceEditExtensionsTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "rdcore-workspace-edit");
    private static readonly DocumentUri First = DocumentUri.From(Wire.FileUri(Path.Combine(Root, "Module1.bas")));
    private static readonly DocumentUri Second = DocumentUri.From(Wire.FileUri(Path.Combine(Root, "Module2.bas")));
    private static readonly ChangeAnnotationIdentifier InAComment = "in a comment";

    private static TextEdit Edit(int line, string text) => new() { Range = new Range(line, 0, line, 3), NewText = text };

    private static AnnotatedTextEdit Annotated(int line, string text) => new() { Range = new Range(line, 0, line, 3), NewText = text, AnnotationId = InAComment };

    private static WorkspaceEditDocumentChange Change(DocumentUri uri, int version, params TextEdit[] edits)
        => new(new TextDocumentEdit { TextDocument = new OptionalVersionedTextDocumentIdentifier { Uri = uri, Version = version }, Edits = new TextEditContainer(edits) });

    private static WorkspaceEdit Versioned() => new()
    {
        DocumentChanges = new Container<WorkspaceEditDocumentChange>(Change(First, 4, Edit(0, "a"), Edit(2, "b")), Change(Second, 7, Edit(1, "c"))),
    };

    // a rename that also renames a name in a comment, which the user is asked to confirm.
    private static WorkspaceEdit WithAConfirmation() => new()
    {
        DocumentChanges = new Container<WorkspaceEditDocumentChange>(Change(First, 4, Edit(0, "a"), Annotated(3, "commented"))),
        ChangeAnnotations = new Dictionary<ChangeAnnotationIdentifier, ChangeAnnotation>
        {
            [InAComment] = new ChangeAnnotation { Label = "a name in a comment", NeedsConfirmation = true },
        },
    };

    private static ClientCapabilities Taking(bool documentChanges, bool annotations = false, params ResourceOperationKind[] resources) => new()
    {
        Workspace = new WorkspaceClientCapabilities
        {
            WorkspaceEdit = new WorkspaceEditCapability
            {
                DocumentChanges = documentChanges,
                ChangeAnnotationSupport = annotations ? new WorkspaceEditSupportCapabilitiesChangeAnnotationSupport() : null,
                ResourceOperations = new Container<ResourceOperationKind>(resources),
            },
        },
    };

    private static string[] Texts(IEnumerable<TextEdit> edits) => [.. edits.Select(edit => edit.NewText)];

    [TestMethod]
    public void AClientThatTakesDocumentChanges_IsSentTheEditAsItIs()
    {
        var edit = Versioned();

        Assert.AreSame(edit, edit.For(Taking(documentChanges: true)));
    }

    [TestMethod]
    [DataRow(false, DisplayName = "a client that says it does not")]
    [DataRow(null, DisplayName = "a client whose capabilities are not known")]
    public void AnyOtherClient_IsSentTheSameEditsAsChanges_ByDocument_InOrder(bool? documentChanges)
    {
        var sent = Versioned().For(documentChanges is { } takes ? Taking(takes) : null);

        Assert.IsNull(sent.DocumentChanges);
        CollectionAssert.AreEqual(new[] { "a", "b" }, Texts(sent.Changes![First]));
        CollectionAssert.AreEqual(new[] { "c" }, Texts(sent.Changes[Second]));
    }

    // an edit that has both is giving its changes as the alternative of its documentChanges: a client is sent one of them, never both of them at once.
    [TestMethod]
    public void AnEditThatHasBoth_IsSentItsChanges_AloneToAClientThatDoesNotTakeDocumentChanges()
    {
        var edit = Versioned() with { Changes = new Dictionary<DocumentUri, IEnumerable<TextEdit>> { [First] = [Edit(0, "a"), Edit(2, "b")], [Second] = [Edit(1, "c")] } };

        var sent = edit.For(Taking(documentChanges: false));

        Assert.IsNull(sent.DocumentChanges);
        CollectionAssert.AreEqual(new[] { "a", "b" }, Texts(sent.Changes![First]), "each edit once");
        CollectionAssert.AreEqual(new[] { "c" }, Texts(sent.Changes[Second]));
    }

    // what the user is asked to confirm is optional: a client that can't ask is sent the edits that need no confirmation, with no annotation.
    [TestMethod]
    [DataRow(true, DisplayName = "a client that takes documentChanges, and not annotations")]
    [DataRow(false, DisplayName = "a client that takes neither")]
    public void AnEditThatNeedsConfirmation_IsLeftOut_ForAClientThatDoesNotTakeAnnotations(bool documentChanges)
    {
        var sent = WithAConfirmation().For(Taking(documentChanges));

        var edits = documentChanges ? sent.DocumentChanges!.Single().TextDocumentEdit!.Edits.ToList() : sent.Changes![First].ToList();
        CollectionAssert.AreEqual(new[] { "a" }, Texts(edits));
        Assert.IsFalse(edits.Any(edit => edit is AnnotatedTextEdit), "no annotation is sent");
        Assert.IsNull(sent.ChangeAnnotations);
    }

    [TestMethod]
    public void AClientThatTakesAnnotations_IsSentThemAsTheyAre()
    {
        var edit = WithAConfirmation();

        Assert.AreSame(edit, edit.For(Taking(documentChanges: true, annotations: true)));
    }

    // changes can't say that a file is created, renamed or deleted: an edit that does is refused to a client that can't apply it, rather than sent to do nothing.
    [TestMethod]
    [DataRow(false, DisplayName = "a client that does not take documentChanges")]
    [DataRow(true, DisplayName = "a client that takes documentChanges, and not file operations")]
    public void AnEditThatCreatesAFile_IsRefused_ToAClientThatCantApplyIt(bool documentChanges)
    {
        var edit = new WorkspaceEdit
        {
            DocumentChanges = new Container<WorkspaceEditDocumentChange>(new WorkspaceEditDocumentChange(new CreateFile { Uri = Second }), Change(First, 4, Edit(0, "a"))),
        };

        _ = Assert.ThrowsExactly<WorkspaceEditNotSupportedException>(() => edit.For(Taking(documentChanges)));
    }

    [TestMethod]
    public void AnEditThatCreatesAFile_IsSent_ToAClientThatSaysItCreatesFiles()
    {
        var edit = new WorkspaceEdit
        {
            DocumentChanges = new Container<WorkspaceEditDocumentChange>(new WorkspaceEditDocumentChange(new CreateFile { Uri = Second }), Change(First, 4, Edit(0, "a"))),
        };

        Assert.AreSame(edit, edit.For(Taking(documentChanges: true, annotations: false, ResourceOperationKind.Create)));
    }

    // a second edit of a document is of the text the first one made, which changes cannot say: it is refused to a client that reads changes alone, and sent as
    // it is to one that takes documentChanges.
    [TestMethod]
    public void ADocumentEditedTwice_IsRefused_ToAClientThatDoesNotTakeDocumentChanges()
    {
        var edit = new WorkspaceEdit { DocumentChanges = new Container<WorkspaceEditDocumentChange>(Change(First, 4, Edit(0, "a")), Change(First, 5, Edit(0, "b"))) };

        var refused = Assert.ThrowsExactly<WorkspaceEditNotSupportedException>(() => edit.For(Taking(documentChanges: false)));
        StringAssert.Contains(refused.Message, "Module1.bas");
        Assert.AreSame(edit, edit.For(Taking(documentChanges: true)));
    }

    [TestMethod]
    [DataRow(true, new[] { "a", "commented" }, DisplayName = "answered yes: made, and no longer asked")]
    [DataRow(false, new[] { "a" }, DisplayName = "answered no: left out, with its annotation")]
    public void AQuestionAnswered_ConfirmsItsEdits_OrLeavesThemOut(bool yes, string[] made)
    {
        var answered = WithAConfirmation().Answered(yes ? [InAComment.Identifier] : []);

        CollectionAssert.AreEqual(made, Texts(answered.DocumentChanges!.Single().TextDocumentEdit!.Edits));
        Assert.IsFalse(answered.ChangeAnnotations?.Values.Any(annotation => annotation.NeedsConfirmation == true) ?? false);
        Assert.AreEqual(yes, answered.ChangeAnnotations?.ContainsKey(InAComment) ?? false);
    }

    [TestMethod]
    public void AFileRenameOfAnAnnotation_IsLeftOutWithIt()
    {
        var rename = new RenameFile { OldUri = First, NewUri = Second, AnnotationId = InAComment };
        var edit = WithAConfirmation() with
        {
            DocumentChanges = new Container<WorkspaceEditDocumentChange>(WithAConfirmation().DocumentChanges!.Append(new WorkspaceEditDocumentChange(rename))),
        };

        Assert.IsFalse(edit.Without(InAComment).DocumentChanges!.Any(change => change.IsRenameFile));
        Assert.IsTrue(edit.Confirmed(InAComment).DocumentChanges!.Any(change => change.IsRenameFile));
    }

    [TestMethod]
    public void AnEditWithoutItsFileRenames_KeepsTheTextEditsOfTheDocumentsAsTheyAreNamed()
    {
        var edit = new WorkspaceEdit
        {
            DocumentChanges = new Container<WorkspaceEditDocumentChange>(
                Change(First, 4, Edit(0, "a")),
                new WorkspaceEditDocumentChange(new RenameFile { OldUri = First, NewUri = Second }),
                Change(Second, 1, Edit(1, "b"))),
        };

        var kept = edit.WithoutFileRenames();

        Assert.AreEqual(First, kept.DocumentChanges!.Single().TextDocumentEdit!.TextDocument.Uri);
        var plain = Versioned();
        Assert.AreSame(plain, plain.WithoutFileRenames(), "an edit that renames no file is itself");
    }

    [TestMethod]
    [DataRow(true, true, DisplayName = "documentChanges and rename")]
    [DataRow(false, false, DisplayName = "rename without documentChanges")]
    public void AClientRenamesFiles_WhenItSaysDocumentChangesAndRename(bool documentChanges, bool renames)
    {
        Assert.AreEqual(renames, Taking(documentChanges, resources: ResourceOperationKind.Rename).TakesResourceOperation(ResourceOperationKind.Rename));
        Assert.IsFalse(Taking(documentChanges: true).TakesResourceOperation(ResourceOperationKind.Rename));
        Assert.IsFalse(((ClientCapabilities?)null).TakesResourceOperation(ResourceOperationKind.Rename));
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(false, false)]
    public void AClientAppliesEdits_WhenItSaysApplyEdit(bool applyEdit, bool applies)
    {
        var client = new ClientCapabilities { Workspace = new WorkspaceClientCapabilities { ApplyEdit = applyEdit } };

        Assert.AreEqual(applies, client.AppliesEdits());
        Assert.IsFalse(new ClientCapabilities().AppliesEdits());
    }

    // ---- a refactoring's edit ----

    private static readonly Uri Created = Wire.FileUri(Path.Combine(Root, "Widget.cls"));

    // Module1 edited at version 4, and Widget.cls created and written whole.
    private static RefactorWorkspaceEdit ARefactoring() => new()
    {
        Created = [Created],
        Documents =
        [
            new RefactorDocumentEdit
            {
                Uri = First.ToUri(), Version = 4, Edits = [new RefactorTextEdit { Range = new SourceRange(2, 4, 2, 9), NewText = "Widget" }],
            },
            new RefactorDocumentEdit
            {
                Uri = Created, Edits = [new RefactorTextEdit { Range = new SourceRange(0, 0, 0, 0), NewText = "Attribute VB_Name = \"Widget\"" }],
            },
        ],
    };

    [TestMethod]
    public void ARefactoringsEdit_CreatesItsDocumentsFirst_NeverOverAFile_ThenEditsEachDocument()
    {
        var changes = ARefactoring().ToWorkspaceEdit().DocumentChanges!.ToArray();

        Assert.AreEqual(3, changes.Length);
        Assert.IsTrue(changes[0].IsCreateFile);
        Assert.AreEqual(DocumentUri.From(Created), changes[0].CreateFile!.Uri);
        Assert.IsFalse(changes[0].CreateFile!.Options?.Overwrite == true || changes[0].CreateFile!.Options?.IgnoreIfExists == true,
            "a file that exists is neither replaced nor taken as created");

        var edited = changes[1].TextDocumentEdit!;
        Assert.AreEqual(First, edited.TextDocument.Uri);
        Assert.AreEqual(4, edited.TextDocument.Version);
        Assert.AreEqual(new Range(2, 4, 2, 9), edited.Edits.Single().Range);
        Assert.AreEqual("Widget", edited.Edits.Single().NewText);

        var written = changes[2].TextDocumentEdit!;
        Assert.AreEqual(DocumentUri.From(Created), written.TextDocument.Uri);
        Assert.IsNull(written.TextDocument.Version);
        Assert.AreEqual("Attribute VB_Name = \"Widget\"", written.Edits.Single().NewText);
    }

    // changes cannot say that a file is created: a refactoring's edit that creates one is refused to a client that reads changes alone, never sent without it.
    [TestMethod]
    public void ARefactoringsEditThatCreatesAFile_IsRefused_ToAClientThatReadsChangesAlone()
    {
        var edit = ARefactoring().ToWorkspaceEdit();

        _ = Assert.ThrowsExactly<WorkspaceEditNotSupportedException>(() => edit.For(Taking(documentChanges: false)));
    }

    [TestMethod]
    [DataRow(true, true, true, true, DisplayName = "documentChanges, create and didCreate")]
    [DataRow(true, true, false, false, DisplayName = "no didCreate: the server is never told of the file")]
    [DataRow(true, false, true, false, DisplayName = "no create")]
    [DataRow(false, true, true, false, DisplayName = "no documentChanges")]
    public void AClientTakesACreatedFile_WhenItCreatesFiles_AndTellsTheServer(bool documentChanges, bool create, bool didCreate, bool takes)
    {
        var client = Taking(documentChanges, resources: create ? [ResourceOperationKind.Create] : []);
        client.Workspace!.FileOperations = new FileOperationsWorkspaceClientCapabilities { DidCreate = didCreate };

        Assert.AreEqual(takes, client.TakesFileCreation());
        Assert.IsFalse(((ClientCapabilities?)null).TakesFileCreation());
    }

    // the client says didCreate in every row, and create in the one that misses rename: neither stands for a rename's.
    [TestMethod]
    [DataRow(true, true, true, true, DisplayName = "documentChanges, rename and didRename")]
    [DataRow(true, true, false, false, DisplayName = "no didRename: the server is never told of the new path")]
    [DataRow(true, false, true, false, DisplayName = "no rename")]
    [DataRow(false, true, true, false, DisplayName = "no documentChanges")]
    public void AClientTakesARenamedFile_WhenItRenamesFiles_AndTellsTheServer(bool documentChanges, bool rename, bool didRename, bool takes)
    {
        var client = Taking(documentChanges, resources: rename ? ResourceOperationKind.Rename : ResourceOperationKind.Create);
        client.Workspace!.FileOperations = new FileOperationsWorkspaceClientCapabilities { DidCreate = true, DidRename = didRename };

        Assert.AreEqual(takes, client.TakesFileRename());
        Assert.IsFalse(((ClientCapabilities?)null).TakesFileRename());
    }

    // ---- a rename's files renamed first ----

    private const string Form = "VERSION 5.00\r\nBegin {C62A69F0} Board\r\n   OleObjectBlob   =   \"Board.frx\":0000\r\nEnd\r\nAttribute VB_Name = \"Board\"\r\n";

    private static DocumentUri In(string name) => DocumentUri.From(Wire.FileUri(Path.Combine(Root, name)));

    // "Board", where a line writes it, to "Panel".
    private static TextEdit Panel(int line, int column) => new() { Range = new Range(line, column, line, column + 5), NewText = "Panel" };

    private static WorkspaceEditDocumentChange Unversioned(string name, params TextEdit[] edits)
        => new(new TextDocumentEdit { TextDocument = new OptionalVersionedTextDocumentIdentifier { Uri = In(name) }, Edits = new TextEditContainer(edits) });

    private static WorkspaceEditDocumentChange Renamed(string from, string to, bool ignoreIfExists = false, ChangeAnnotationIdentifier? annotation = null)
        => new(new RenameFile
        {
            OldUri = In(from),
            NewUri = In(to),
            Options = new RenameFileOptions { Overwrite = false, IgnoreIfExists = ignoreIfExists },
            AnnotationId = annotation,
        });

    private static WorkspaceEdit Of(params WorkspaceEditDocumentChange[] changes) => new() { DocumentChanges = new Container<WorkspaceEditDocumentChange>(changes) };

    // a form's rename: the text, the form's two files, then the text of the renamed form that names its .frx.
    private static WorkspaceEdit FormRename() => Of(
        Change(In("Board.frm"), 3, Panel(1, 17), Panel(4, 21)),
        Change(In("Module1.bas"), 7, Panel(1, 4)),
        Renamed("Board.frm", "Panel.frm"),
        Renamed("Board.frx", "Panel.frx"),
        Unversioned("Panel.frm", Panel(2, 24)));

    private static async Task<(WorkspaceEditFilesResult Result, string[] Files)> ApplyAsync(WorkspaceEdit edit, int formVersion)
    {
        var files = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            [Path.Combine(Root, "Board.frm")] = new(Form),
            [Path.Combine(Root, "Board.frx")] = new(new byte[] { 1, 2, 3 }),
            [Path.Combine(Root, "Module1.bas")] = new("Sub Go()\r\n    Board.Show\r\nEnd Sub\r\n"),
        });
        var result = await new WorkspaceEditFiles(files, ModuleFileText.DefaultAnsiCodePage)
            .ApplyAsync(edit, uri => uri.Equals(In("Module1.bas")) ? 7 : formVersion, CancellationToken.None);
        return (result, [.. files.AllFiles.Order(StringComparer.Ordinal).Select(path => $"{Path.GetFileName(path)} {Convert.ToBase64String(files.File.ReadAllBytes(path))}")]);
    }

    [TestMethod]
    public async Task AFormsRename_RenamesItsFilesBeforeItsText_AndLeavesTheSameFiles()
    {
        var reordered = FormRename().WithFileRenamesFirst();

        var changes = reordered.DocumentChanges!.ToList();
        CollectionAssert.AreEqual(new[] { false, true, true, false, false }, changes.Select(change => change.IsRenameFile).ToArray());
        Assert.AreEqual(0, changes[0].TextDocumentEdit!.Edits.Count(), "only the version is checked before the renames");
        CollectionAssert.AreEqual(
            new[] { ("Board.frm", (int?)3), ("Panel.frm", null), ("Module1.bas", 7) },
            changes.Where(change => change.IsTextDocumentEdit).Select(change => change.TextDocumentEdit!.TextDocument)
                .Select(document => (Path.GetFileName(document.Uri.GetFileSystemPath()), document.Version)).ToArray());

        var asMade = await ApplyAsync(FormRename(), formVersion: 3);
        var asReordered = await ApplyAsync(reordered, formVersion: 3);
        Assert.IsTrue(asMade.Result.Applied, asMade.Result.FailureReason);
        Assert.IsTrue(asReordered.Result.Applied, asReordered.Result.FailureReason);
        CollectionAssert.AreEqual(asMade.Files, asReordered.Files);
        Assert.IsFalse((await ApplyAsync(reordered, formVersion: 4)).Result.Applied, "a form that changed since is still refused");
    }

    [TestMethod]
    public void ARenameThatChangesTheCaseAlone_IsReordered()
    {
        var edit = Of(Unversioned("board.cls", Panel(0, 0)), Renamed("board.cls", "Board.cls"));

        Assert.IsTrue(edit.WithFileRenamesFirst().DocumentChanges!.First().IsRenameFile);
    }

    [TestMethod]
    [DataRow("skipped", DisplayName = "a rename skipped over a file that exists")]
    [DataRow("annotated", DisplayName = "a rename the user can leave out")]
    [DataRow("deleted", DisplayName = "a deleted file")]
    [DataRow("chain", DisplayName = "a file renamed twice")]
    [DataRow("old name", DisplayName = "a text edited under a name its file no longer has")]
    [DataRow("shared line", DisplayName = "a line edited before and after the rename")]
    [DataRow("added line", DisplayName = "a line added before the rename")]
    public void AnEditThatMightMeanSomethingElseReordered_IsLeftAsItIs(string what)
    {
        var before = Unversioned("Board.frm", what == "added line" ? new TextEdit { Range = new Range(1, 0, 1, 0), NewText = "\r\n" } : Panel(1, 17));
        var rename = Renamed("Board.frm", "Panel.frm", ignoreIfExists: what == "skipped", annotation: what == "annotated" ? InAComment : null);
        var after = Unversioned(what == "old name" ? "Board.frm" : "Panel.frm", Panel(what == "shared line" ? 1 : 2, 24));
        var edit = what switch
        {
            "deleted" => Of(before, rename, after, new WorkspaceEditDocumentChange(new DeleteFile { Uri = In("Board.frx") })),
            "chain" => Of(before, rename, after, Renamed("Panel.frm", "Other.frm")),
            _ => Of(before, rename, after),
        };

        Assert.AreSame(edit, edit.WithFileRenamesFirst());
    }
}
