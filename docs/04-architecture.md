# Architecture

## The pieces

```mermaid
flowchart LR
    A["View (C#)"] --> B["NativeApi (DllImport)"] --> C["yurba-embed.dll (YurbaEmbed's C API)"] --> D["the engine"]
```

`View` owns a `ye_view*`. `Update()` calls `ye_view_update` and then polls the DLL's event queue
(`ye_view_poll_event`), raising one C# event per queued event. Nothing calls back into C# except the resource handler,
which the DLL calls on its worker threads.

## Source layout

```
src/View.cs         Settings, YurbaEmbed, View, PageRequest, FileRequest
src/Json.cs         Json and Json.Serialize
src/NativeApi.cs    the C API declarations, KeyMods, MouseButton, Resource, MonoPInvokeCallbackAttribute
tests/              the checks against the real DLL
```

## C# functions for pages

The C API has no `expose`: a page's `yurba.native.a.b(x, y)` arrives as a request of the type `"yurba.native"` with
`{"name": "a.b", "args": [x, y]}`. `View` keeps its own table of the functions given to `Expose`, calls the one named,
and answers with `ye_view_respond` (the result as JSON) or `ye_view_reject` (the error text). Answers from other
threads go straight to the DLL, which delivers them at the next update.

## Mono, IL2CPP and .NET

Strings cross as UTF-8 by hand, so the same code runs on Mono, IL2CPP and .NET. Unity's IL2CPP finds native callbacks
by the name of the `MonoPInvokeCallback` attribute, so the library declares its own and needs no Unity assembly. The
resource handler finds its `View` through a weak `GCHandle`, which stays valid across garbage collections and does not keep the view alive.

Next: [Testing](05-testing.md).
