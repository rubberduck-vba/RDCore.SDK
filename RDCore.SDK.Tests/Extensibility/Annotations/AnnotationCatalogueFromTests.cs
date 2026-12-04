using Microsoft.Extensions.Logging;
using NSubstitute;
using RDCore.SDK.Extensibility;
using RDCore.SDK.Extensibility.Annotations;

namespace RDCore.SDK.Tests.Extensibility.Annotations;

/// <summary>
/// The catalogue the platform makes from the extensions a provider discovers (<see cref="AnnotationCatalogue.From"/>).
/// </summary>
[TestClass]
public sealed class AnnotationCatalogueFromTests
{
    private sealed class WarningLogger : ILogger
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    private static ExtensionInfo Extension(string title, string annotation) => new()
    {
        Name = title,
        Title = title,
        Version = new Version(1, 0),
        Publisher = string.Empty,
        PublisherWebUrl = string.Empty,
        Description = string.Empty,
        FileHash = string.Empty,
        Capabilities = [],
        Annotations = [new AnnotationDeclaration { Name = annotation, Targets = AnnotationTargets.Member }],
    };

    [TestMethod]
    public void FindsTheAnnotationsOfEveryDiscoveredExtension()
    {
        var provider = Substitute.For<IExtensionsProvider>();
        provider.Discover().Returns([Extension("First", "Alpha"), Extension("Second", "Beta")]);
        var logger = new WarningLogger();

        var catalogue = AnnotationCatalogue.From(provider, logger);

        Assert.IsNotNull(catalogue.Find("Alpha"));
        Assert.IsNotNull(catalogue.Find("Beta"));
        Assert.IsEmpty(logger.Warnings);
    }

    [TestMethod]
    public void IsEmptyAndLogsOneWarningWhenDiscoveryFails()
    {
        var provider = Substitute.For<IExtensionsProvider>();
        provider.Discover().Returns(_ => throw new IOException("the extensions folder is unreadable"));
        var logger = new WarningLogger();

        var catalogue = AnnotationCatalogue.From(provider, logger);

        Assert.IsEmpty(catalogue.Declarations.ToArray());
        Assert.HasCount(1, logger.Warnings);
        StringAssert.Contains(logger.Warnings[0], "the extensions folder is unreadable");
    }
}
