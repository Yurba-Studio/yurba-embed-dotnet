# YurbaEmbed.NET

The C# API of YurbaEmbed: web pages inside games and programs written in C#, over `yurba-embed.dll`

[Documentation](docs/index.md) ⋅ [Getting started](docs/01-start.md) ⋅ [Building](docs/02-building.md) ⋅ [API](docs/03-api.md)

```csharp
using Yurba.Embed;

YurbaEmbed.Initialize(new Settings { StorageDir = "save/web" });
var view = new View(1280, 720);
view.ServeFolder("https://ui.game/", @"C:\Game\ui");
view.Expose("inventory.get", args => player.Inventory);     // await yurba.native.inventory.get()
view.MessageReceived += (type, data) => Log(type);          // yurba.send(type, data)
view.Load("https://ui.game/index.html");
// every frame: if (view.Update()) view.RenderD3D11(texture);
```

## What it has

- **Views**: pages from a URL, HTML text, a served folder or a C# resource handler, rendered into memory (all or only
  what changed), or into a Direct3D 11 texture, also on a render thread.
- **Events** raised from `Update()` on the view's thread: messages, requests, loading, title, cursor, console, refused
  navigations, `window.print()`, file choosers, with the sender's origin.
- **C# functions for pages**: `yurba.native.<name>()` returns a promise answered by a sync or async C# function;
  objects and `byte[]` cross as JSON.
- **`Json`**: an immutable value with chains that never throw, and `Json.Serialize` for any .NET value.
- **Input**: mouse, wheel, keys, text, focus, hit tests and the IME caret.

The library `Yurba.Embed` (netstandard2.1, C# 9) runs on .NET Core 3.0+, .NET 5+, Mono, and Unity 2021.3+ with Mono
or IL2CPP. The NuGet package `Yurba.Embed` carries `yurba-embed.dll` (Windows x64) and the CRT DLLs it is built
against (`vcruntime140*.dll`, `msvcp140*.dll`).

## Build and test

```
cd tests
dotnet run -c Release
cd ..\src
dotnet pack -c Release -o <folder>
```
