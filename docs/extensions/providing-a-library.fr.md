# Fournir une bibliothèque
<sup>_This document is available in [English](providing-a-library.md)_</sup>

Une extension peut fournir une bibliothèque à RD-VBA : des modules qu'un projet référence par leur nom, et dont l'hôte d'environnement exécute les procédures par le code de l'extension. Cette page construit la bibliothèque `RDTest`, dont un test unitaire appelle le module `Assert`.

| Partie | Où | Rôle |
|---|---|---|
| Description | `Symbols/RDTest.json`, dans le dossier de l'extension | Déclare les modules, les membres et les paramètres de la bibliothèque. |
| Fabrique | Une classe qui implémente [IExtensionLibraryFactory](xref:RDCore.SDK.Extensibility.Libraries.IExtensionLibraryFactory) | Crée le fournisseur de chaque session d'exécution. |
| Fournisseur | Un [IExternalCallProvider](xref:RDCore.SDK.Runtime.Abstract.Execution.IExternalCallProvider) | Exécute les appels des membres de la bibliothèque. |
| Attribut | `[assembly: ProvidesLibrary<TFactory>("RDTest")]`, sur l'assembly de l'extension | Nomme la bibliothèque et sa fabrique. |
| Entrée du manifeste | `Libraries`, dans `extension.manifest.json` | Écrite par `rdc describe-ext` à partir de l'attribut. |

## 1. Décrire les symboles

La description est un fichier JSON au format du dossier `Symbols` de la plateforme ([LibraryDescription](xref:RDCore.SDK.Runtime.Libraries.LibraryDescription)). Son `name` est le nom de la bibliothèque.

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

Un paramètre dont le texte nomme une classe ou une fonction du programme appelant l'indique avec `textName`, à partir de la version 11 du format ([ParameterTextName](xref:RDCore.SDK.Runtime.Libraries.ParameterTextName)) : `"textName": { "names": "classOrFunction", "givesTypeOf": "Name" }`.

Le fichier est livré dans le dossier de l'extension, à `Symbols/<Name>.json`, sauf si l'attribut nomme un autre chemin :

```xml
<None Include="Symbols/RDTest.json" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
```

Un projet qui référence la bibliothèque se lie à ces symboles comme il se lie à ceux d'une bibliothèque du noyau. Dans son `.rdproj` :

```json
"References": [ { "Name": "RDTest" } ]
```

## 2. Écrire le fournisseur

Chaque procédure d'un module de bibliothèque porte une clé, `Library.Module.Procedure/method` ([LibrarySymbolReader.ExternalTargetOf](xref:RDCore.SDK.Runtime.Libraries.LibrarySymbolReader)). Le fournisseur répond aux appels dont le membre porte l'une de ses clés, et à aucun autre.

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

- L'hôte d'environnement crée un fournisseur par session d'exécution : ce qu'un fournisseur conserve appartient à cette session.
- Le pipeline de la session interroge d'abord les fournisseurs de la plateforme, puis les bibliothèques des extensions, puis les serveurs d'automatisation. Un appel d'une bibliothèque d'extension n'atteint jamais un serveur d'automatisation.
- Les appels d'un fournisseur sont dans `ExecutionCategory.Workspace`, que la politique d'exécution ne refuse jamais, sauf si son `CategoryOf` en décide autrement. Un membre qui joint un serveur, par un socket local aussi, répond `ExecutionCategory.Network`. Un membre qui lit, écrit ou vide le presse-papiers répond `ExecutionCategory.Clipboard`.
- Une exception levée par la fabrique ou le fournisseur est une erreur interne de l'appel, et la session continue.
- Un appel qui attend quelque chose hors de la session lui passe le `Cancellation` de la requête. Quand ce jeton met fin à l'attente, le fournisseur appelle `session.Halt.Request(RuntimeHaltKind.Break, request.CallSite)` et renvoie son erreur : l'appel se termine en arrêt, et aucun gestionnaire d'erreurs ne s'exécute.

## 3. Ce que le fournisseur peut utiliser de RD-VBA

La fabrique reçoit un [IExtensionRuntime](xref:RDCore.SDK.Extensibility.Libraries.IExtensionRuntime) : ce que le fournisseur peut atteindre de RD-VBA, sans référencer le runtime qui l'implémente.

| Membre | Ce qu'il fait | Erreurs |
|---|---|---|
| `Compare.Equal(left, right)` | `left = right` ([**MS-VBAL §5.6.9.5**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/f8acd631-55c1-4199-bc1e-022aaab6d9c8)), avec l'`Option Compare` du module qui a fait l'appel. | 13 Type mismatch |
| `Compare.Is(left, right)` | `left Is right` ([**MS-VBAL §5.6.9.7**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/4730e541-8747-4259-ae76-128c7024b3b8)). | 424 Object required, pour un opérande qui n'est pas un objet |
| `LetCoerce(value, type)` | Convertit une valeur vers un type déclaré, comme le fait une affectation ([**MS-VBAL §5.5.1.2**](https://learn.microsoft.com/en-us/openspecs/microsoft_general_purpose_programming_languages/ms-vbal/3e5fb49f-eb20-4562-a6bd-4a26dc5fa733)). | 6 Overflow, 13 Type mismatch |
| `Report(kind, message, callSite)` | Rapporte un résultat à l'exécutant de la session d'exécution, dans la réponse de l'exécution (`HostRunSessionExecuteResult.Reports`). Un rapport fait hors d'une session d'exécution est ignoré. | Aucune |
| `TryGetProcedure(value, out procedure)` | La procédure que désigne une valeur faite par `AddressOf`. `False` pour toute autre valeur, et là où l'hôte ne le dit pas. | Aucune |
| `Error(number, location, verbose)` | L'erreur d'exécution `number`, avec la description que RD-VBA lui donne. | L'erreur elle-même |
| `Error(number, description, source, location, verbose)` | Une erreur propre à la bibliothèque : `Err.Description` et `Err.Source` sont ceux donnés, ou la description de RD-VBA et le nom du projet là où ils sont `null`. | L'erreur elle-même |
| `Json.ToJson(value, typedLeaves, site, out json)` | La valeur JSON d'une valeur RD-VBA, comme `JsonValue.Serialize` la lit. Avec `typedLeaves`, une feuille est une valeur .NET du type de la valeur (un `Date` en `DateTime`). | 13 Type mismatch, ou l'erreur levée par un membre qu'elle lit |
| `Json.FromJson(json, declared, site)` | La valeur d'un type déclaré qu'est une valeur JSON, comme `JsonValue.Deserialize` la donne. | 6, 13, 94, ou l'erreur levée par un membre |
| `Json.FromJson(json, into, options, site)` | Remplit une instance de classe à partir d'un objet JSON, comme le fait `JsonValue.Deserialize(json, Into, Options)`. | 13, 438, 449, 451, 457, ou l'erreur levée par un membre |

Un rapport ne met fin à rien : le code continue après l'appel. Une assertion rapporte ce qu'elle a constaté, là où une erreur d'exécution mettrait fin au test, ou serait ignorée par un `On Error Resume Next`.

## 4. Déclarer la bibliothèque

```csharp
[assembly: ProvidesLibrary<RDTestLibraryFactory>("RDTest")]
```

- L'attribut s'applique à l'assembly de l'extension, celle qui accompagne son exécutable et que lit `rdc describe-ext`.
- La fabrique est une classe publique dotée d'un constructeur public. Les services de l'hôte en donnent les paramètres, comme l'`IConfiguration` et l'`ILoggerFactory` de l'hôte. Un hôte sans services, comme un programme compilé, ne crée qu'une fabrique dotée d'un constructeur sans paramètre. La fabrique peut se trouver dans une autre assembly du dossier de l'extension.
- Une fabrique `IDisposable` ou `IAsyncDisposable` est libérée avec les bibliothèques des extensions ([ExtensionLibraries](xref:RDCore.SDK.Extensibility.Libraries.ExtensionLibraries)), que les services d'un hôte libèrent quand l'hôte se termine : l'endroit où fermer ce que la fabrique garde pour toutes les sessions, comme un pool de connexions.
- `Description` nomme un autre fichier de description, relatif au dossier de l'extension, avec `/` entre ses dossiers.
- Une assembly peut fournir plusieurs bibliothèques. Deux attributs qui nomment la même bibliothèque sont une erreur de `rdc describe-ext`.

Voir [ProvidesLibraryAttribute&lt;TFactory&gt;](xref:RDCore.SDK.Extensibility.Libraries.ProvidesLibraryAttribute%601).

## 5. L'entrée du manifeste

`rdc describe-ext` écrit une entrée par attribut dans les `Libraries` du manifeste ([ExtensionLibrary](xref:RDCore.SDK.Extensibility.Libraries.ExtensionLibrary)) :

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

| Champ | Valeur |
|---|---|
| `Name` | Le nom de l'attribut. |
| `Description` | Le fichier de description, relatif au dossier de l'extension. |
| `Assembly` | Le fichier de l'assembly qui contient la fabrique. |
| `Factory` | Le nom complet du type de la fabrique. |
| `SdkVersion` | La version de `RDCore.SDK` que référence l'assembly de la fabrique. |

## La version du SDK

La plateforme n'offre une bibliothèque que si son `SdkVersion` est compatible avec le `RDCore.SDK` qu'exécute la plateforme ([PlatformVersion](xref:RDCore.SDK.Platform.PlatformVersion), `IsCompatibleWith`). Avant la 1.0, les versions majeure et mineure doivent correspondre : un fournisseur construit avec la 0.2.8 s'exécute sur une 0.2.x, et non sur la 0.3.0. Quand l'entrée n'a pas de `SdkVersion`, c'est le `SdkVersion` de l'extension qui décide.

Les plateformes 0.6 font exception à cette règle pour les versions correctives : construisez le fournisseur avec la version corrective de `RDCore.SDK` de la plateforme, ou une plus ancienne de la 0.6, car la bibliothèque d'un fournisseur construit avec une version corrective plus récente n'y fonctionne pas.

Une bibliothèque incompatible est refusée avec un avertissement qui nomme les deux versions, et ni ses symboles ni ses appels ne sont offerts.

## Le contexte de chargement

L'hôte d'environnement charge l'assembly de la fabrique, et les assemblies dont elle dépend, dans un contexte de chargement propre à l'extension. Le serveur de l'extension n'est pas chargé : le fournisseur n'en a besoin de rien.

- Une assembly que la plateforme peut charger est la copie de la plateforme, de sorte que les types du SDK sont ceux de la plateforme.
- Toute autre assembly est la copie du dossier de l'extension. Une assembly satellite est lue dans le sous-dossier de sa culture (`fr/`).
- Une fabrique qui ne peut être chargée ou créée produit un avertissement. Les symboles de sa bibliothèque restent offerts, et ses appels échouent.

## Ce que la plateforme refuse

La plateforme découvre les extensions une seule fois, à la première utilisation. Une bibliothèque refusée produit un avertissement qui en donne la raison, et ni ses symboles ni ses appels ne sont offerts.

| Refus | Raison |
|---|---|
| Aucune version du SDK | Ni l'entrée ni l'extension n'indique avec quel `RDCore.SDK` elle est construite. |
| SDK incompatible | La version n'est pas compatible avec celle de la plateforme. |
| Fichiers hors du dossier | La description ou l'assembly n'est pas dans le dossier de l'extension. |
| Nom déjà pris | Une autre extension fournit une bibliothèque de ce nom : celle de la première extension est offerte. |
| Description illisible | La description ne peut être lue, ou décrit une bibliothèque d'un autre nom. |

Une bibliothèque du noyau du même nom est celle à laquelle un projet se lie : une bibliothèque d'extension ne masque jamais une bibliothèque du noyau.
