# Providing a library
<sup>_Ce document est disponible en [français](providing-a-library.fr.md)_</sup>

An extension can provide a library to RD-VBA: modules that a project references by name, whose procedures the environment host runs through the extension's code. This page builds the `RDTest` library, whose `Assert` module a unit test calls.

| Part | Where | Role |
|---|---|---|
| Description | `Symbols/RDTest.json`, in the extension's folder | Declares the library's modules, members and parameters. |
| Factory | A class that implements [IExtensionLibraryFactory](xref:RDCore.SDK.Extensibility.Libraries.IExtensionLibraryFactory) | Makes the provider of each runtime session. |
| Provider | An [IExternalCallProvider](xref:RDCore.SDK.Runtime.Abstract.Execution.IExternalCallProvider) | Runs the calls of the library's members. |
| Attribute | `[assembly: ProvidesLibrary<TFactory>("RDTest")]`, on the extension's assembly | Names the library and its factory. |
| Manifest entry | `Libraries`, in `extension.manifest.json` | Written by `rdc describe-ext` from the attribute. |

## 1. Describe the symbols

The description is a JSON file in the format of the platform's own `Symbols` folder ([LibraryDescription](xref:RDCore.SDK.Runtime.Libraries.LibraryDescription)). Its `name` is the library's name.

```json
{
  "formatVersion": 7,
  "name": "RDTest",
  "description": "RD-VBA unit testing",
  "modules": [
    {
      "name": "Assert",
      "description": "Checks a test's results.",
      "members": [
        {
          "name": "IsTrue",
          "description": "Fails the test unless Condition is True.",
          "parameters": [
            { "name": "Condition", "type": "Boolean", "isByVal": true },
            { "name": "Message", "type": "String", "isByVal": true, "isOptional": true, "defaultValue": "\"\"" }
          ]
        }
      ]
    }
  ]
}
```

A parameter whose text names a class or a function of the calling program states it with `textName`, from format version 11 ([ParameterTextName](xref:RDCore.SDK.Runtime.Libraries.ParameterTextName)): `"textName": { "names": "classOrFunction", "givesTypeOf": "Name" }`.

The file ships in the extension's folder, at `Symbols/<Name>.json` unless the attribute names another path:

```xml
<None Include="Symbols/RDTest.json" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
```

A project that references the library binds to these symbols as it binds to a core library's. In its `.rdproj`:

```json
"References": [ { "Name": "RDTest" } ]
```

## 2. Write the provider

Each procedure of a library module carries a key, `Library.Module.Procedure/method` ([LibrarySymbolReader.ExternalTargetOf](xref:RDCore.SDK.Runtime.Libraries.LibrarySymbolReader)). The provider answers the calls whose member carries one of its keys, and no other.

```csharp
public sealed class RDTestLibraryFactory : IExtensionLibraryFactory
{
    public IExternalCallProvider Create(IRuntimeSession session, IExtensionRuntime runtime) => new AssertCallProvider(runtime);
}

internal sealed class AssertCallProvider(IExtensionRuntime runtime) : IExternalCallProvider
{
    private const string IsTrue = "RDTest.Assert.IsTrue/method";

    public bool CanDispatch(ExternalCallRequest request)
        => string.Equals(request.Member.GetProperty(SymbolProperties.ExternalTarget), IsTrue, StringComparison.OrdinalIgnoreCase);

    public RuntimeSemanticsEvaluationResult Dispatch(ExternalCallRequest request, IRuntimeSymbolResolver resolver)
    {
        var parameters = ((VBProcedureMemberSymbol)request.Member).Parameters;
        if (ArgumentOf(request, parameters, 0, resolver) is not VBBooleanValue condition || !(bool)condition.Value)
        {
            runtime.Report("Failed", "Assert.IsTrue: the condition is False.", request.CallSite);
        }

        return RuntimeSemanticsEvaluationResult.Success(VBVoidValue.Void);
    }

    // MS-VBAL §5.3.1.11: an argument passed by reference is the variable, read as the parameter declares it.
    private static VBTypedValue ArgumentOf(
        ExternalCallRequest request, ImmutableArray<VBParameterSymbol> parameters, int index, IRuntimeSymbolResolver resolver)
    {
        var argument = request.Arguments[index];
        var declared = parameters[index].ResolvedType;
        while (argument is VBRuntimeReference reference && resolver.TryRead(reference, declared, out var cell))
        {
            argument = cell.Value;
        }

        return declared.CreateValue(new ValueBindingHandle(argument));
    }
}
```

- The environment host makes one provider per runtime session: what a provider keeps belongs to that session.
- The session's pipeline asks the platform's own providers first, then the extensions' libraries, then the automation servers. A call of an extension's library never reaches an automation server.
- A provider's calls are in `ExecutionCategory.Workspace`, which the execution policy never refuses, unless its `CategoryOf` says otherwise. A member that reaches a server, through a local socket included, answers `ExecutionCategory.Network`. A member that reads, writes or empties the clipboard answers `ExecutionCategory.Clipboard`.
- An exception that the factory or the provider throws is an internal error of the call, and the session goes on.
- A call that waits on something outside the session passes the request's `Cancellation` to it. When that token ends the wait, the provider calls `session.Halt.Request(RuntimeHaltKind.Break, request.CallSite)` and returns its error: the call ends as a break, and no error handler runs.

## 3. What the provider may use of RD-VBA

The factory receives an [IExtensionRuntime](xref:RDCore.SDK.Extensibility.Libraries.IExtensionRuntime): what the provider may reach of RD-VBA, without referencing the runtime that implements it.

| Member | What it does | Errors |
|---|---|---|
| `Compare.Equal(left, right)` | `left = right` ([**MS-VBAL §5.6.9.5**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/f8acd631-55c1-4199-bc1e-022aaab6d9c8)), with the `Option Compare` of the module that made the call. | 13 Type mismatch |
| `Compare.Is(left, right)` | `left Is right` ([**MS-VBAL §5.6.9.7**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/4730e541-8747-4259-ae76-128c7024b3b8)). | 424 Object required, for an operand that is not an object |
| `LetCoerce(value, type)` | Coerces a value to a declared type, as an assignment does ([**MS-VBAL §5.5.1.2**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/3e5fb49f-eb20-4562-a6bd-4a26dc5fa733)). | 6 Overflow, 13 Type mismatch |
| `Report(kind, message, callSite)` | Reports an outcome to the runner of the run session, in the answer of the run (`HostRunSessionExecuteResult.Reports`). A report made outside a run session is dropped. | None |
| `TryGetProcedure(value, out procedure)` | The procedure that a value made by `AddressOf` stands for. `False` for any other value, and where the host does not say. | None |
| `Error(number, location, verbose)` | The run-time error `number`, with RD-VBA's description of it. | The error itself |
| `Error(number, description, source, location, verbose)` | An error of the library's own: `Err.Description` and `Err.Source` are the ones given, or RD-VBA's description and the project's name where they are `null`. | The error itself |
| `Json.ToJson(value, typedLeaves, site, out json)` | The JSON value of an RD-VBA value, as `JsonValue.Serialize` reads it. With `typedLeaves`, a leaf is a .NET value of the value's type (a `Date` as a `DateTime`). | 13 Type mismatch, or the error a member it reads raised |
| `Json.FromJson(json, declared, site)` | The value of a declared type that a JSON value is, as `JsonValue.Deserialize` gives it. | 6, 13, 94, or the error a member raised |
| `Json.FromJson(json, into, options, site)` | Fills a class instance from a JSON object, as `JsonValue.Deserialize(json, Into, Options)` does. | 13, 438, 449, 451, 457, or the error a member raised |

A report ends nothing: the code goes on after the call. An assertion reports what it found, where a run-time error would end the test, or be ignored by an `On Error Resume Next`.

## 4. Declare the library

```csharp
[assembly: ProvidesLibrary<RDTestLibraryFactory>("RDTest")]
```

- The attribute goes on the extension's assembly, the one beside its executable that `rdc describe-ext` reads.
- The factory is a public class with a public constructor. The host's services give its parameters, such as the host's `IConfiguration` and `ILoggerFactory`. A host with no services, such as a built program, makes only a factory with a parameterless constructor. The factory may be in another assembly of the extension's folder.
- A factory that is `IDisposable` or `IAsyncDisposable` is disposed of with the extensions' libraries ([ExtensionLibraries](xref:RDCore.SDK.Extensibility.Libraries.ExtensionLibraries)), which a host's services dispose of as the host ends: the place to close what the factory holds for every session, such as a connection pool.
- `Description` names another description file, relative to the extension's folder, with `/` between its folders.
- An assembly may provide several libraries. Two attributes that name one library are an error of `rdc describe-ext`.

See [ProvidesLibraryAttribute&lt;TFactory&gt;](xref:RDCore.SDK.Extensibility.Libraries.ProvidesLibraryAttribute%601).

## 5. The manifest entry

`rdc describe-ext` writes one entry per attribute in the manifest's `Libraries` ([ExtensionLibrary](xref:RDCore.SDK.Extensibility.Libraries.ExtensionLibrary)):

```json
"Libraries": [
  {
    "Name": "RDTest",
    "Description": "Symbols/RDTest.json",
    "Assembly": "RDCore.UnitTesting.Runtime.dll",
    "Factory": "RDCore.UnitTesting.Runtime.RDTestLibraryFactory",
    "SdkVersion": "0.2.8"
  }
]
```

| Field | Value |
|---|---|
| `Name` | The attribute's name. |
| `Description` | The description file, relative to the extension's folder. |
| `Assembly` | The file of the assembly that holds the factory. |
| `Factory` | The factory's full type name. |
| `SdkVersion` | The version of `RDCore.SDK` that the factory's assembly references. |

## The SDK version

The platform offers a library only when its `SdkVersion` is compatible with the `RDCore.SDK` the platform runs ([PlatformVersion](xref:RDCore.SDK.Platform.PlatformVersion), `IsCompatibleWith`). Before 1.0, the major and minor versions must match: a provider built against 0.2.8 runs on 0.2.x, and not on 0.3.0. When the entry has no `SdkVersion`, the extension's own `SdkVersion` decides.

The 0.6 platforms are an exception to that rule for patch versions: build the provider against the platform's own `RDCore.SDK` patch or an older one of 0.6, because the library of a provider built against a newer patch does not work there.

A library that is not compatible is refused with a warning that names both versions, and neither its symbols nor its calls are offered.

## The load context

The environment host loads the factory's assembly, and the assemblies it depends on, into a load context of the extension's own. The extension's server is not loaded: the provider needs nothing of it.

- An assembly the platform can load is the platform's copy, so the SDK's types are the platform's.
- Any other assembly is the copy in the extension's folder. A satellite assembly is read from its culture's subfolder (`fr/`).
- A factory that cannot be loaded or made is a warning. Its library's symbols are still offered, and its calls fail.

## What the platform refuses

The platform discovers the extensions once, on first use. A library it refuses is a warning that says why, and neither its symbols nor its calls are offered.

| Refusal | Reason |
|---|---|
| No SDK version | Neither the entry nor the extension says which `RDCore.SDK` it is built against. |
| Incompatible SDK | The version is not compatible with the platform's. |
| Files outside the folder | The description or the assembly is not in the extension's folder. |
| Name taken | Another extension provides a library of that name: the first extension's is offered. |
| Unreadable description | The description cannot be read, or describes a library of another name. |

A core library of the same name is the one a project binds to: an extension library never shadows a core library.
