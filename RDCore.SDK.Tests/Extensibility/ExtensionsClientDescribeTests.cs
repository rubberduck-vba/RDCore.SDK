using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Annotations;
using RDCore.SDK.Platform;
using RDCore.SDK.Server.Configuration;
using System.Globalization;
using System.IO.Abstractions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

namespace RDCore.Tests.Extensibility;

/// <summary>
/// An extension is described (<c>rdc describe-ext</c>) from its executable, in its own folder: its executable is hashed, and its assembly, the <c>.dll</c> of
/// the same name beside it, is reflected. The executable is <c>My.Extension.exe</c> on Windows and <c>My.Extension</c> elsewhere; the assembly is
/// <c>My.Extension.dll</c> on both.
/// </summary>
// mutates the RDCORE_PLATFORM_ROOT process environment variable and the working directory.
[TestClass]
[DoNotParallelize]
public sealed class ExtensionsClientDescribeTests
{
    private const string Title = "My.Extension";

    private string _root = null!;
    private string _folder = null!;
    private string _workingDirectory = null!;

    [TestInitialize]
    public void CreateExtensionFolder()
    {
        _root = Path.Combine(Path.GetTempPath(), "RDCore", "describe", Guid.NewGuid().ToString("N"));
        _folder = Path.Combine(_root, "Extensions", Title);
        Directory.CreateDirectory(_folder);
        // any managed assembly will do as the extension's: this one.
        File.Copy(typeof(ExtensionsClientDescribeTests).Assembly.Location, Path.Combine(_folder, $"{Title}.dll"));
        Environment.SetEnvironmentVariable(PlatformEnvironment.RootEnvironmentVariable, _root);
        _workingDirectory = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_folder);
    }

    [TestCleanup]
    public void DeleteExtensionFolder()
    {
        Directory.SetCurrentDirectory(_workingDirectory);
        Environment.SetEnvironmentVariable(PlatformEnvironment.RootEnvironmentVariable, TestPlatformRoot.Path);
        Directory.Delete(_root, recursive: true);
    }

    private static ExtensionsClient CreateSut() => new(
        Options.Create(new SdkAppOptions()),
        Substitute.For<IExtensionManifestValidationService>(),
        new FileSystem(),
        new PlatformEnvironment(new FileSystem()),
        Substitute.For<ILogger<ExtensionsClient>>());

    [TestMethod]
    [DataRow("My.Extension.exe", DisplayName = "an executable named as on Windows")]
    [DataRow("My.Extension", DisplayName = "an executable named as elsewhere")]
    public void AnExtension_IsDescribedFromTheAssemblyBesideItsExecutable(string executable)
    {
        // the apphost's bytes are only hashed, never run.
        byte[] apphost = [0x7f, 0x45, 0x4c, 0x46, 1, 2, 3];
        File.WriteAllBytes(Path.Combine(_folder, executable), apphost);

        var info = CreateSut().Describe(executable, "described");

        Assert.IsNotNull(info);
        Assert.AreEqual(executable, info.Name);
        Assert.AreEqual(Title, info.Title);
        Assert.AreEqual(Convert.ToBase64String(SHA512.HashData(apphost)), info.FileHash);
        Assert.AreEqual(typeof(ExtensionsClientDescribeTests).Assembly.GetName().Version, info.Version);
    }

    // its code, its resources and its settings are in the files beside the executable; the manifest, which holds the hashes, is not among them.
    [TestMethod]
    public void AnExtension_IsDescribedWithTheHashOfEveryFileOfItsFolder_ButItsManifest()
    {
        var executable = OperatingSystem.IsWindows() ? $"{Title}.exe" : Title;
        File.WriteAllBytes(Path.Combine(_folder, executable), [1, 2, 3]);
        Directory.CreateDirectory(Path.Combine(_folder, "fr"));
        File.WriteAllBytes(Path.Combine(_folder, "fr", $"{Title}.resources.dll"), [4, 5]);
        File.WriteAllText(Path.Combine(_folder, ExtensionPackageManifest.FileName), "{}");

        var info = CreateSut().Describe(executable, "described");

        Assert.IsNotNull(info?.FileHashes);
        CollectionAssert.AreEquivalent(
            new[]
            {
                $"{executable}={Convert.ToBase64String(SHA512.HashData([1, 2, 3]))}",
                $"{Title}.dll={Convert.ToBase64String(SHA512.HashData(File.ReadAllBytes(Path.Combine(_folder, $"{Title}.dll"))))}",
                $"fr/{Title}.resources.dll={Convert.ToBase64String(SHA512.HashData([4, 5]))}",
            },
            info.FileHashes.Select(file => $"{file.Key}={file.Value}").ToArray());
    }

    // the executable named by its path, from a working directory that is not its folder: the folder it is in is the extension's, wherever the describe runs.
    [TestMethod]
    [DataRow(true, DisplayName = "an absolute path")]
    [DataRow(false, DisplayName = "a path relative to the working directory")]
    public void AnExtension_NamedByItsPath_IsDescribedFromItsOwnFolder(bool absolute)
    {
        var executable = OperatingSystem.IsWindows() ? $"{Title}.exe" : Title;
        File.WriteAllBytes(Path.Combine(_folder, executable), [1, 2, 3]);
        Directory.SetCurrentDirectory(_root);
        var path = absolute ? Path.Combine(_folder, executable) : Path.Combine("Extensions", Title, executable);

        var info = CreateSut().Describe(path, "described");

        Assert.IsNotNull(info);
        Assert.AreEqual(executable, info.Name, "the manifest names the executable by its file name");
        Assert.AreEqual(Title, info.Title);
    }

    // an executable in a folder that is not one of the extensions folder's is not an extension of the platform, whatever the working directory is: here, the
    // extension's own folder.
    [TestMethod]
    public void AnExecutableOutsideTheExtensionsFolder_IsNotDescribed()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_root, "not-extensions", Title)).FullName;
        File.Copy(Path.Combine(_folder, $"{Title}.dll"), Path.Combine(outside, $"{Title}.dll"));
        File.WriteAllBytes(Path.Combine(outside, $"{Title}.exe"), [1, 2, 3]);

        Assert.IsNull(CreateSut().Describe(Path.Combine(outside, $"{Title}.exe"), "described"));
    }

    // this test assembly, the extension's here, references the SDK it runs with: its manifest says an SDK the platform can start it with.
    [TestMethod]
    public void AnExtensionsSdkVersion_IsTheSdkItsAssemblyReferences()
    {
        File.WriteAllBytes(Path.Combine(_folder, $"{Title}.exe"), [1, 2, 3]);
        var referenced = typeof(ExtensionInfo).Assembly.GetName().Version!;

        var info = CreateSut().Describe($"{Title}.exe", "described");

        Assert.IsNotNull(info?.SdkVersion);
        Assert.AreEqual(new Version(referenced.Major, referenced.Minor, referenced.Build), info.SdkVersion.Core);
        var platform = ExtensionManifestValidationService.SdkVersion;
        Assert.IsTrue(info.SdkVersion.IsCompatibleWith(platform), $"{info.SdkVersion.Text} works with {platform.Text}");
    }

    // this test assembly declares one annotation, Fixture(Label), described in English, and in French without its parameter (AnnotationFixtures).
    // The language server reads them back from the manifest file without starting the extension.
    [TestMethod]
    public void AnExtensionsAnnotations_AreWrittenIntoItsManifest_DescribedInEachLanguage()
    {
        File.WriteAllBytes(Path.Combine(_folder, $"{Title}.exe"), [1, 2, 3]);

        var described = CreateSut().Describe($"{Title}.exe", "described");
        Assert.IsNotNull(described);
        var info = JsonSerializer.Deserialize<ExtensionInfo>(JsonSerializer.Serialize(described))!;

        var fixture = Assert.ContainsSingle(info.Annotations);
        Assert.AreEqual("Fixture", fixture.Name);
        Assert.AreEqual(AnnotationTargets.Member, fixture.Targets);
        Assert.AreEqual("Label", Assert.ContainsSingle(fixture.Parameters).Name);
        Assert.AreEqual("Marks a fixture.", info.AnnotationDescriptions["en"]["Fixture"]);
        Assert.AreEqual("The fixture's label.", info.AnnotationDescriptions["en"]["Fixture_Label"]);
        Assert.AreEqual("Marque un montage.", info.AnnotationDescriptions["fr"]["Fixture"]);
        Assert.AreEqual("Marque un montage.", new AnnotationCatalogue([info.AnnotationSet]).DescriptionOf(fixture, CultureInfo.GetCultureInfo("fr-CA")));
    }

    // an assembly the process has not loaded, made for the test under a name of its own: describe leaves no file of its folder open, which on Windows
    // is what lets the folder be deleted, and leaves the assembly loaded in no context of the caller's. The RDCore.SDK attribute it declares is the
    // caller's type.
    [TestMethod]
    public void ADescribedExtensionsFolder_CanBeDeleted_AndItsAssemblyIsNotLeftLoaded()
    {
        var name = "Described." + Guid.NewGuid().ToString("N");
        var built = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = new Version(1, 2, 3, 0) }, typeof(object).Assembly);
        built.SetCustomAttribute(new CustomAttributeBuilder(typeof(DiagnosticPrefixAttribute).GetConstructor([typeof(string)])!, ["XYZ"]));
        built.DefineDynamicModule(name).DefineType("Fixture", TypeAttributes.Public).CreateType();
        built.Save(Path.Combine(_folder, $"{Title}.dll"));
        File.WriteAllBytes(Path.Combine(_folder, $"{Title}.exe"), [1, 2, 3]);

        var info = CreateSut().Describe($"{Title}.exe", "described");

        Assert.IsNotNull(info);
        Assert.AreEqual(new Version(1, 2, 3, 0), info.Version);
        Assert.AreEqual("XYZ", info.DiagnosticPrefix);
        Assert.IsFalse(AssemblyLoadContext.Default.Assemblies.Any(assembly => assembly.GetName().Name == name));
        Directory.SetCurrentDirectory(_root);
        Directory.Delete(_folder, recursive: true);
        Assert.IsFalse(Directory.Exists(_folder));
    }

    // the manifest describe writes is the one an extension package carries: installing reads its runtime identifier from it.
    [TestMethod]
    [DataRow("linux-arm64", DisplayName = "published for a runtime")]
    [DataRow(null, DisplayName = "published for none")]
    public void ADescribedExtensionsRuntimeIdentifier_IsTheOneItsPackageIsInstalledBy(string? runtimeIdentifier)
    {
        File.WriteAllBytes(Path.Combine(_folder, $"{Title}.exe"), [1, 2, 3]);

        var info = CreateSut().Describe($"{Title}.exe", "described", runtimeIdentifier);

        Assert.IsNotNull(info);
        Assert.AreEqual(runtimeIdentifier, info.RuntimeIdentifier);
        var packaged = ExtensionPackageManifest.Parse(JsonSerializer.SerializeToUtf8Bytes(info));
        Assert.AreEqual(runtimeIdentifier, packaged.RuntimeIdentifier);
        Assert.AreEqual(Title, packaged.Title);
    }
}
