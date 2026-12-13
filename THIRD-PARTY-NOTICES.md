# Third-party notices

AudioDeck inclui um único pacote NuGet de terceiros (Velopack), apenas nos builds distribuídos pelo GitHub.

| Componente | Origem | Licença | Notas |
|---|---|---|---|
| .NET 10 runtime + Windows Desktop (WPF) | Microsoft | MIT | Incluído no build self-contained. Texto da licença: https://github.com/dotnet/runtime/blob/main/LICENSE.TXT e https://github.com/dotnet/wpf/blob/main/LICENSE.TXT |
| Velopack 1.2.161 (instalador e atualizações) | Velopack Ltd. | MIT | https://github.com/velopack/velopack/blob/develop/LICENSE — excluído dos builds Steam (`DistributionChannel=Steam`). |
| Windows Core Audio APIs | Microsoft (sistema operativo) | Parte do Windows | Usadas via COM interop. Nenhum binário é redistribuído. |
| Fontes Segoe UI / Segoe UI Variable | Microsoft (sistema operativo) | Parte do Windows | Referenciadas pelo nome e **não** redistribuídas. |

Os ícones e o logótipo do AudioDeck são originais deste projeto.

Ao adicionar uma dependência, acrescenta uma linha a esta tabela antes do merge.
