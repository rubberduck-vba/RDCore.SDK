using System.Globalization;
using RDCore.SDK.Semantics.Refactoring;

namespace RDCore.SDK.Tests.Semantics;

/// <summary>
/// Why a rename is refused, and what the lenses of an interface's members say, in each language of the user interface.
/// </summary>
[TestClass]
public sealed class RefactoringTitlesTests
{
    [TestMethod]
    public void EveryRefusalOfARename_HasItsOwnText_InEachLanguage()
    {
        foreach (var kind in Enum.GetValues<RenameRefusalKind>())
        {
            var english = RefactoringTitles.RenameRefusal(kind, "Foo", culture: CultureInfo.GetCultureInfo("en"));
            var french = RefactoringTitles.RenameRefusal(kind, "Foo", culture: CultureInfo.GetCultureInfo("fr"));

            Assert.AreNotEqual(kind.ToString(), english, $"{kind} has no English text.");
            Assert.AreNotEqual(english, french, $"{kind} has no French text.");
        }
    }

    // a rename is refused for what the resolver bound, never for what a name looks like: no refusal speaks of a naming convention.
    [TestMethod]
    public void NoRefusalOfARename_SpeaksOfAConvention()
    {
        var conventional = Enum.GetValues<RenameRefusalKind>()
            .SelectMany(kind => new[] { "en", "fr" }.Select(language => RefactoringTitles.RenameRefusal(kind, "Foo", culture: CultureInfo.GetCultureInfo(language))))
            .Where(text => text.Contains("convention", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.IsEmpty(conventional, string.Join(Environment.NewLine, conventional));
    }

    [TestMethod]
    [DataRow("en", "'Class1_Foo' handles an event or implements an interface member: renamed, it would do neither. "
        + "The workspace declares neither the source its name begins with, nor the event or member it is bound to.")]
    [DataRow("fr", "« Class1_Foo » gère un événement ou implémente un membre d'interface : renommé, il ne ferait ni l'un ni l'autre. "
        + "L'espace de travail ne déclare ni la source par laquelle son nom commence, ni l'événement ou le membre auquel il est lié.")]
    public void ABoundHandlerOrImplementation_SaysWhatItIsBoundTo_AndThatTheWorkspaceDeclaresNeitherPart(string language, string expected)
        => Assert.AreEqual(expected, RefactoringTitles.RenameRefusal(RenameRefusalKind.BoundHandlerOrImplementation, "Class1_Foo", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'Workbook_Open' is a procedure of a document module whose host is not known: what the host calls it for is not known, and the rename could make that call fail.")]
    [DataRow("fr", "« Workbook_Open » est une procédure d'un module de document dont l'hôte n'est pas connu : ce pour quoi l'hôte l'appelle n'est pas connu, et le renommage pourrait faire échouer cet appel.")]
    public void AProcedureOfADocumentModuleWithAnUnknownHost_SaysThatWhatTheHostCallsItForIsNotKnown(string language, string expected)
        => Assert.AreEqual(expected, RefactoringTitles.RenameRefusal(RenameRefusalKind.UnknownDocumentHost, "Workbook_Open", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'Foo' already means Module1.Foo at Module2 4:12: the rename would change what the code refers to.")]
    [DataRow("fr", "« Foo » désigne déjà Module1.Foo à Module2 4:12 : le renommage changerait ce à quoi le code fait référence.")]
    public void ARefusedRename_NamesTheNameWhatElseItMeans_AndWhere(string language, string expected)
        => Assert.AreEqual(expected, RefactoringTitles.RenameRefusal(RenameRefusalKind.Conflict, "Foo", "Module1.Foo", "Module2 4:12", CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'AModuleNameOfMoreThanThirtyOneCharacters' is too long for the name of a module, which is at most 31 characters long.")]
    [DataRow("fr", "« AModuleNameOfMoreThanThirtyOneCharacters » est trop long pour le nom d'un module, qui compte au plus 31 caractères.")]
    public void AModuleNameTooLong_NamesTheNewName_AndTheMostCharactersAModuleNameHas(string language, string expected)
        => Assert.AreEqual(expected,
            RefactoringTitles.RenameRefusal(RenameRefusalKind.ModuleNameTooLong, "AModuleNameOfMoreThanThirtyOneCharacters", "31", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'Text1' is the value of UpDown1.BuddyControl, which may name the control: renaming a control that a property of its form names is not supported yet.")]
    [DataRow("fr", "« Text1 » est la valeur de UpDown1.BuddyControl, qui peut nommer le contrôle : renommer un contrôle que nomme une propriété de son formulaire n'est pas encore pris en charge.")]
    public void AControlNamedByAProperty_NamesTheControl_AndTheProperty(string language, string expected)
        => Assert.AreEqual(expected,
            RefactoringTitles.RenameRefusal(RenameRefusalKind.ControlNamedByProperty, "Text1", "UpDown1.BuddyControl", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'OkButton' cannot be renamed in its form's .frx file: the reason.")]
    [DataRow("fr", "« OkButton » ne peut être renommé dans le fichier .frx de son formulaire : the reason.")]
    public void AUserFormControlTheWriterDoesNotRename_NamesTheControl_AndTheWritersReason(string language, string expected)
        => Assert.AreEqual(expected,
            RefactoringTitles.RenameRefusal(RenameRefusalKind.UserFormControlNotWritten, "OkButton", "the reason.", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "'Text1' is a control of a form whose document, Board.xaml, cannot be read as it is now: the control is not renamed. "
        + "Correct the document, then rename the control.")]
    [DataRow("fr", "« Text1 » est un contrôle d'un formulaire dont le document, Board.xaml, est illisible dans son état actuel : "
        + "le contrôle n'est pas renommé. Corrigez le document, puis renommez le contrôle.")]
    public void AControlOfADocumentThatCannotBeRead_NamesTheControl_AndTheDocument(string language, string expected)
        => Assert.AreEqual(expected,
            RefactoringTitles.RenameRefusal(RenameRefusalKind.FormDocumentNotRead, "Text1", "Board.xaml", culture: CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", 0, "0 implementations")]
    [DataRow("en", 1, "1 implementation")]
    [DataRow("en", 3, "3 implementations")]
    [DataRow("fr", 0, "0 implémentation")]
    [DataRow("fr", 1, "1 implémentation")]
    [DataRow("fr", 3, "3 implémentations")]
    public void TheLensOfAnInterfaceMember_CountsItsImplementations_AsEachLanguageCountsThem(string language, int count, string expected)
        => Assert.AreEqual(expected, RefactoringTitles.Implementations(count, CultureInfo.GetCultureInfo(language)));

    [TestMethod]
    [DataRow("en", "implements IShape.Area")]
    [DataRow("fr", "implémente IShape.Area")]
    public void TheLensOfAnImplementation_NamesTheInterfaceAndTheMemberItImplements(string language, string expected)
        => Assert.AreEqual(expected, RefactoringTitles.Implements("IShape", "Area", CultureInfo.GetCultureInfo(language)));
}
