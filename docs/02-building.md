# Building

YurbaEmbed.NET is one library and a test program, built with the .NET SDK:

| Project | What it has |
| --- | --- |
| `src/Yurba.Embed.csproj` | The library `Yurba.Embed` (netstandard2.1, C# 9) and the NuGet package of the same name |
| `tests/Yurba.Embed.Tests.csproj` | The [checks](05-testing.md), a console program (`net10.0`, x64) |

The library runs on .NET Core 3.0+ and .NET 5+, Mono, and Unity 2021.3+ with Mono or IL2CPP; .NET Framework has no
netstandard2.1. It calls `yurba-embed.dll` (Windows x64), YurbaEmbed's C API.

## Requirements

| Name | Version | Where |
| --- | --- | --- |
| .NET SDK | any that builds netstandard2.1; .NET 10 for the tests | https://dotnet.microsoft.com/download |
| `yurba-embed.dll` | C API version `NativeApi.ApiVersion` (6) | YurbaEmbed's `yurba-embed-dll` target, preset `x64-release` ([YurbaEmbed: Building](https://github.com/Yurba-Studio/yurba-embed/blob/main/docs/02-building.md)) |

`YurbaEmbed.Initialize` returns false when the DLL's `ye_api_version()` differs from `NativeApi.ApiVersion`.

## Building from source

Build YurbaEmbed's `yurba-embed-dll` with the `x64-release` preset first. Both projects take the DLL and the CRT DLLs
next to it (`vcruntime140*.dll`, `msvcp140*.dll`) from `..\YurbaEmbed\dist\x64-release`; pass
`-p:YurbaEmbedDist=<folder>\` (with the trailing backslash) for another place.

```
cd src
dotnet pack -c Release -o <folder>
```

The package `Yurba.Embed` holds `lib/netstandard2.1/Yurba.Embed.dll` and, when they were found,
`runtimes/win-x64/native/yurba-embed.dll` with `yurba-embed.snapshot.bin` and the CRT DLLs, so a .NET program that references the package gets the
native files copied next to it. The version is `<Version>` in `src/Yurba.Embed.csproj`. Warnings are errors.

## Using it from another project

Reference the package:

```xml
<PackageReference Include="Yurba.Embed" Version="0.1.0" />
```

Or reference the project and copy `yurba-embed.dll`, `yurba-embed.snapshot.bin` (a faster first start) and the CRT DLLs next to the program, as
`tests/Yurba.Embed.Tests.csproj` does:

```xml
<ProjectReference Include="path\to\YurbaEmbed.NET\src\Yurba.Embed.csproj" />
<None Include="$(YurbaEmbedDist)yurba-embed.dll;$(YurbaEmbedDist)yurba-embed.snapshot.bin;$(YurbaEmbedDist)vcruntime140*.dll;$(YurbaEmbedDist)msvcp140*.dll"
      CopyToOutputDirectory="PreserveNewest" Visible="false" />
```

Next: [API](03-api.md).
