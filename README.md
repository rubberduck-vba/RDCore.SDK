# RDCore.SDK
<sup>_Ce document est disponible en [français](./README.fr.md)_</sup>

![VIVAT CUCUMIS](./assets/vivat-cucumis-stonecore.png)
<h6 align='center'>V I V A T ❤️ C U C U M I S ™</h6>
<p align='center'><small><a href='https://rubberduckvba.ca'>rubberduckvba.ca</a></small></p>
<hr/>

## Overview

RDCore.SDK is the language model of the [RDCore](https://github.com/rubberduck-vba/RDCore) platform: the MS-VBAL types, symbols, syntax trees, semantics and diagnostics, with the plumbing every platform component shares (hosting, configuration, logging, workspaces, the server and client app bases). Every RDCore component and extension builds on it. It depends on [RDCore.SDK.Protocols](https://github.com/rubberduck-vba/RDCore.SDK.Protocols), what a client of the platform needs and nothing else.

[![NuGet](https://img.shields.io/nuget/vpre/RDCore.SDK)](https://www.nuget.org/packages/RDCore.SDK)
[![Build and Test](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml/badge.svg)](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml)
[![Coverage](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/rubberduck-vba/RDCore.SDK/badges/coverage.json)](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml)

## Installation

The package is on NuGet. Each version is an **alpha** prerelease: the API will change before 1.0.

```
dotnet add package RDCore.SDK --prerelease
```

It targets .NET 11 (`net11.0`) and brings RDCore.SDK.Protocols with it.

## Building from source

From the repository root, with the .NET 11 SDK:

```
dotnet build RDCore.SDK.slnx
dotnet test RDCore.SDK.slnx
```

## Documentation

- [Home](https://rubberduck-vba.github.io/RDCore.SDK/)
- [API](https://rubberduck-vba.github.io/RDCore.SDK/api/RDCore.SDK.html)

## See also

- [The RDCore.SDK documentation](https://rubberduck-vba.github.io/RDCore.SDK/)
- [RDCore](https://github.com/rubberduck-vba/RDCore): the platform, its runtime and its language server
- [RDCore.SDK.Protocols](https://github.com/rubberduck-vba/RDCore.SDK.Protocols): the client protocol this package depends on
- [RD-VBAL](https://rubberduck-vba.github.io/RDCore/specs/rd-vbal.html): how RDCore implements the language specification
- [Code of Conduct](CODE_OF_CONDUCT.md)
- [Contributing](CONTRIBUTING.md): open to individuals under the [CLA](CLA.md); corporate contributions are planned

> [!IMPORTANT]
> **License:** RDCore.SDK is licensed under the **MIT** license ([LICENSE](LICENSE)). A French version of the license is available on request. [NOTICE.md](NOTICE.md) names the third-party code the library includes, with its license. The platform built on it, the RD-VBA runtime included, is in the [RDCore](https://github.com/rubberduck-vba/RDCore) repository, under the **GPLv3 or later**. What you build with RDCore is yours (see [RDCore's NOTICE](https://github.com/rubberduck-vba/RDCore/blob/main/NOTICE.md)).

<hr/>
<p align='center'><img alt='Logo™ 9562-7303 Québec inc.' src='./assets/vector-ducky.svg' style='width:200px; align:center;' /></p>
<h6 align='center'>V I V A T ❤️ C U C U M I S ™</h6>
<p align='center' style='font-size:8pt;'>
<small>© Copyright <strong>9562-7303 Québec inc.</strong> (2026)<br/><em>Seul, &quot;Rubberduck&quot; est utilisé pour fins de référence au projet open-source legacy <strong>utilisé publiquement ainsi depuis 2015</strong> et sans lien ni affiliation avec tout tiers détenteur d'une marque semblable dans quelque juridiction que ce soit.<br/>&quot;Rubberduck VBA&quot;, &quot;RDCore&quot; et &quot;VIVAT CUCUMIS&quot; sont des marques de commerce revendiquées par 9562-7303 Québec inc. (en attente); Toutes les marques appartiennent à leur détenteur respectif.<br/>RDCore.SDK n'est pas un produit de Microsoft et n'est pas affilié à Microsoft, ni directement, ni indirectement.</em><br/><br/><em>If used alone, &quot;Rubberduck&quot; is used as a reference to the legacy open-source project <strong>the same way it has been used publicly since 2015</strong> and without any links or affiliation with any third-party trademark holders of a similar trademark in any jurisdiction.<br/>&quot;Rubberduck VBA&quot;, &quot;RDCore&quot; and &quot;VIVAT CUCUMIS&quot; are trademarks claimed by 9562-7303 Québec inc. (pending). All trademarks belong to their respective owners.<br/>RDCore.SDK is not a Microsoft product and is not affiliated with Microsoft, directly or indirectly.</em></small>
</p>
