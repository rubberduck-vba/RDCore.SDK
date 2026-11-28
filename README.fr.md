# RDCore.SDK
<sup>_This document is available in [English](./README.md)_</sup>

![VIVAT CUCUMIS](./assets/vivat-cucumis-stonecore.png)
<h6 align='center'>V I V A T ❤️ C U C U M I S ™</h6>
<p align='center'><small><a href='https://rubberduckvba.ca'>rubberduckvba.ca</a></small></p>
<hr/>

## Aperçu

RDCore.SDK est le modèle du langage de la plateforme [RDCore](https://github.com/rubberduck-vba/RDCore) : les types, symboles, arbres syntaxiques, sémantique et diagnostics MS-VBAL, avec la plomberie que partagent tous les composants de la plateforme (hébergement, configuration, journalisation, espaces de travail, bases des applications serveur et client). Chaque composant et chaque extension de RDCore s'appuie sur lui. Il dépend de [RDCore.SDK.Protocols](https://github.com/rubberduck-vba/RDCore.SDK.Protocols), ce dont un client de la plateforme a besoin et rien d'autre.

[![NuGet](https://img.shields.io/nuget/vpre/RDCore.SDK)](https://www.nuget.org/packages/RDCore.SDK)
[![Build and Test](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml/badge.svg)](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml)
[![Coverage](https://img.shields.io/endpoint?url=https://raw.githubusercontent.com/rubberduck-vba/RDCore.SDK/badges/coverage.json)](https://github.com/rubberduck-vba/RDCore.SDK/actions/workflows/build.yml)

## Installation

Le paquet est sur NuGet. Chaque version est une préversion **alpha** : l'API changera avant la version 1.0.

```
dotnet add package RDCore.SDK --prerelease
```

Il cible .NET 11 (`net11.0`) et apporte RDCore.SDK.Protocols avec lui.

## Compiler à partir des sources

À partir de la racine du dépôt, avec le SDK .NET 11 :

```
dotnet build RDCore.SDK.slnx
dotnet test RDCore.SDK.slnx
```

## Documentation

- [Accueil](https://rubberduck-vba.github.io/RDCore.SDK/)
- [API](https://rubberduck-vba.github.io/RDCore.SDK/api/RDCore.SDK.html)

## Voir aussi

- [La documentation de RDCore.SDK](https://rubberduck-vba.github.io/RDCore.SDK/)
- [RDCore](https://github.com/rubberduck-vba/RDCore) : la plateforme, son _runtime_ et son serveur de langage
- [RDCore.SDK.Protocols](https://github.com/rubberduck-vba/RDCore.SDK.Protocols) : le protocole client dont ce paquet dépend
- [RD-VBAL](https://rubberduck-vba.github.io/RDCore/specs/rd-vbal.html) : comment RDCore implémente la spécification du langage
- [Code de conduite](CODE_OF_CONDUCT.fr.md)
- [Contribuer](CONTRIBUTING.md) : ouvert aux individus selon le [CLA](CLA.fr.md); les contributions corporatives sont prévues

> [!IMPORTANT]
> **Licence :** RDCore.SDK est distribué sous la licence **MIT** ([LICENSE](LICENSE)). Une version française de la licence est disponible sur demande. [NOTICE.md](NOTICE.md) nomme le code tiers que la bibliothèque contient, avec sa licence. La plateforme construite sur lui, incluant le _runtime_ RD-VBA, se trouve dans le dépôt [RDCore](https://github.com/rubberduck-vba/RDCore), sous **GPLv3 ou toute version ultérieure**. Ce que vous construisez avec RDCore vous appartient (voir l'[AVIS de RDCore](https://github.com/rubberduck-vba/RDCore/blob/main/NOTICE.md)).

<hr/>
<p align='center'><img alt='Logo™ 9562-7303 Québec inc.' src='./assets/vector-ducky.svg' style='width:200px; align:center;' /></p>
<h6 align='center'>V I V A T ❤️ C U C U M I S ™</h6>
<p align='center' style='font-size:8pt;'>
<small>© Copyright <strong>9562-7303 Québec inc.</strong> (2026)<br/><em>Seul, &quot;Rubberduck&quot; est utilisé pour fins de référence au projet open-source legacy <strong>utilisé publiquement ainsi depuis 2015</strong> et sans lien ni affiliation avec tout tiers détenteur d'une marque semblable dans quelque juridiction que ce soit.<br/>&quot;Rubberduck VBA&quot;, &quot;RDCore&quot; et &quot;VIVAT CUCUMIS&quot; sont des marques de commerce revendiquées par 9562-7303 Québec inc. (en attente); Toutes les marques appartiennent à leur détenteur respectif.<br/>RDCore.SDK n'est pas un produit de Microsoft et n'est pas affilié à Microsoft, ni directement, ni indirectement.</em><br/><br/><em>If used alone, &quot;Rubberduck&quot; is used as a reference to the legacy open-source project <strong>the same way it has been used publicly since 2015</strong> and without any links or affiliation with any third-party trademark holders of a similar trademark in any jurisdiction.<br/>&quot;Rubberduck VBA&quot;, &quot;RDCore&quot; and &quot;VIVAT CUCUMIS&quot; are trademarks claimed by 9562-7303 Québec inc. (pending). All trademarks belong to their respective owners.<br/>RDCore.SDK is not a Microsoft product and is not affiliated with Microsoft, directly or indirectly.</em></small>
</p>
