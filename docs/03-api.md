# API

Namespace `Yurba.Embed`. A view belongs to the thread that calls its `Update`: create it, call it and get its events
there, except where a section says otherwise.

## `YurbaEmbed` and `Settings`

```csharp
bool ok = YurbaEmbed.Initialize(new Settings
{
    Jit = true,              // false: the JavaScript interpreter only
    Network = true,          // false: no network; only served folders, the resource handler and local files
    CacheDir = null,         // the HTTP disk cache; null: none
    StorageDir = "save/web", // localStorage, IndexedDB, compiled scripts; null: in memory only
    AdapterLuid = 0,         // the GPU to draw on (DXGI adapter LUID); 0: the default one
});
// ...
YurbaEmbed.Shutdown();       // after every view is disposed
```

| Member | What it does |
| --- | --- |
| `Initialize(settings = null)` | Starts the engine, once, before any view; `null` uses the defaults above. False if the engine can't start or `yurba-embed.dll` is of another API version than `NativeApi.ApiVersion`. |
| `Shutdown()` | Stops the engine. |
| `AdapterLuid` | The GPU in use. |
| `TextureAdapterLuid(texture)` | The GPU of a Direct3D 11 texture, for `Settings.AdapterLuid`, so the view draws on the same GPU. |

## `View`

```csharp
var view = new View(width, height, scale: 1f, transparent: true);   // device pixels; scale: device px per CSS px
view.Load("https://ui.game/index.html");
view.LoadHtml("<h1>Hi</h1>", "https://ui.game/");    // without a base URL: https://ui.game/
view.Resize(w, h);                                   // scale 0: keep
view.Dispose();
```

The constructor throws `InvalidOperationException` before `YurbaEmbed.Initialize`. Properties: `Url`, `Title`,
`Loading`, `Width`, `Height`, `Handle` (the C API's `ye_view*`), `IsDisposed`. Any call on a disposed view throws
`ObjectDisposedException`.

- `view.ServeFolder("https://ui.game/", folder)` serves a folder; a URL ending in `/` reads `index.html`. It runs
  entirely inside the DLL, with no C# on worker threads.
- `view.SetResourceHandler(url => ...)` returns `new Resource(bytes, mime)`, or `null` to fall back to served folders.
  It is called before served folders, on worker threads. A handler that throws counts
  as `null`; `SetResourceHandler(null)` removes it.

## Events

Events are raised inside `Update()`, on its thread:

| Event | When |
| --- | --- |
| `MessageReceived(string type, Json data)` | `yurba.send(type, data)` |
| `RequestReceived(PageRequest r)` | `yurba.request(type, data)` (not `yurba.native`); answer with `r.Respond(value)` or `r.Reject(text)`. Without a handler the page's promise rejects. |
| `Loaded(string url, string error)` | A page finished loading; `error` is `""` on success. |
| `TitleChanged(string)`, `CursorChanged(string)` | The page's title, the CSS cursor (`"pointer"`, `"text"`...). |
| `ConsoleMessage(ConsoleLevel, string)` | `console.log` and script errors; `ConsoleLevel` is `Log`, `Info`, `Warn`, `Error` or `Debug`. |
| `NavigationRefused(string url)` | A navigation outside `SetNavigation`'s prefixes, for example to open it in a browser. |
| `PrintRequested()` | `window.print()` |
| `FilesRequested(FileRequest r)` | `<input type=file>`: `r.Multiple`, `r.Directory`, `r.Accept`, `r.Patterns`; answer with `r.Answer(paths)` or `r.Cancel()`. Without a handler the page gets no files. |

`PageRequest` and `FileRequest` are answered once, now or later, from any thread. `PageRequest` has `Id`, `Type`,
`Data` and `Origin`; `Respond(value)` writes the value with `Json.Serialize` (no value: `undefined`), and
`Reject(text)` rejects the page's promise with `Error(text)`. `FileRequest.Patterns` is the `accept` attribute as a
file dialog filter (`"*.png;*.jpg"`), empty for any file.

Inside `MessageReceived` and `RequestReceived` handlers and C# functions, `view.EventOrigin` is the origin
(`"https://ui.game"`) of the page that sent the message or call, which tells the view's own page from a frame in it.
It is `""` elsewhere and for a page without an origin; `PageRequest.Origin` keeps it for a later answer.

## C# functions for pages

```csharp
view.Expose("math.add", args => args[0].AsNumber() + args[1].AsNumber());
view.Expose("inventory.get", args => player.Inventory);            // objects become JSON
view.Expose("log", args => Console.WriteLine(args[0].AsString()));  // void: the page gets undefined
view.Expose("save", async args => { await SaveAsync(); return true; });
view.Expose("load", async args => { await LoadAsync(); });         // async without a result
view.Expose("image.flip", args => Flip(args[0].AsBytes()));        // Uint8Array in, byte[] out
view.Unexpose("inventory.*");
```

The page calls them as `await yurba.native.math.add(2, 3)`.

- `args` is the JSON array of the call's arguments; the result is written with `Json.Serialize`.
- A returned `Task` is awaited, and its continuation answers from the thread it completes on.
- An exception rejects the page's promise with the exception's message; a cancelled task rejects with "cancelled"; an
  unknown name rejects with "yurba.native.x is not a function".
- `Unexpose("inventory.*")` removes every function under `inventory`, `Unexpose("log")` one function; `Expose` with a
  `null` handler removes it too.

## Talking to the page

```csharp
view.Send("score", 120);                          // yurba.on('score', n => ...)
view.Send("state", new { level = 3, name = "ж" }); // any .NET value as JSON
view.SendJson("raw", "{\"a\":1}");                // already JSON
view.Eval("document.body.classList.add('paused')");
view.SetNavigation(new[] { "https://ui.game/" }); // other URLs raise NavigationRefused
view.TrimMemory();                                // on a loading screen: the page's garbage and freed memory
```

`Send` writes the value with `Json.Serialize`; without a value the page gets `undefined`. `SetNavigation(null)` allows
every URL again.

## `Json`

An immutable JSON value. Reading a missing index or key gives `Json.Undefined`, so chains never throw:

```csharp
Json j = Json.Parse("{\"items\":[{\"name\":\"меч\"}]}");
string name = j["items"][0]["name"].AsString();     // "меч"
int n = j["missing"][3].AsInt(-1);                  // -1
foreach (Json item in j["items"]) ...
string text = j.ToString();                         // JSON text
```

- Readers: `Kind` (`Undefined`, `Null`, `Bool`, `Number`, `String`, `Array`, `Object`), `IsUndefined`, `IsNull` (null
  or undefined), `IsBytes`, `Count`, `Keys`, `Has(key)`, `AsString`, `AsNumber`, `AsInt`, `AsLong`, `AsBool`,
  `AsBytes`, each with a fallback. Numbers, strings and booleans convert into each other: `AsInt` reads `"5"` as 5.
- `AsBytes` reads `{"$bytes": base64}` (a page's `Uint8Array` or `ArrayBuffer`) or an array of numbers.
- Enumerating gives the array items, or the object values.
- `Json.Parse` gives `Undefined` for an empty string and throws `FormatException` for invalid JSON; a repeated key
  keeps the last value, as `JSON.parse` does. `ToString()` writes `undefined` as `null`.
- `Json.Serialize(object)` writes `null`, `bool`, numbers, strings, `char`, enums (as numbers), `DateTime` (ISO 8601),
  `Json`, `byte[]` (as `{"$bytes": base64}`, a `Uint8Array` in the page), dictionaries (keys as strings), other
  enumerables (arrays), and other objects by their public fields and properties. NaN and infinities become `null`.
- `Json.From(object)`, `Json.Of(...)`, `Json.Quote(string)`; `Json.Null` and `Json.Undefined`.

## Input

All in view device pixels:

| Call | What it does |
| --- | --- |
| `MouseMove(x, y)`, `MouseDown(x, y, button)`, `MouseUp(x, y, button)` | `MouseButton.Left` (default), `Middle`, `Right` |
| `MouseWheel(x, y, deltaY, deltaX)` | CSS pixels; a notch is about 100 |
| `MouseLeave()` | The pointer left the view. |
| `KeyDown(vk, key, mods)`, `KeyUp(vk, key, mods)` | `key` is `KeyboardEvent.key`, `null` to derive it from `vk`; `mods` is `KeyMods.Ctrl`, `Shift`, `Alt`. `KeyDown` returns true if the page took the key. |
| `Char(codePoint)`, `Text(string)` | Typed characters; `Text` sends a string, surrogate pairs as one code point. |
| `SetFocus(bool)` | The view has the keyboard focus. |
| `HitTest(x, y)` | Interface under the point; if not, the click belongs to the scene. |
| `CaretRect(out x, out y, out width, out height)` | Where to put the IME candidate window; false if no text field is focused. |

## Rendering

| Call | What it does |
| --- | --- |
| `bool Update()` | Runs timers, network, animations and layout, raises events; true if the picture changed. |
| `int IdleMs` | How long `Update` may wait: 0 while anything moves. |
| `RenderBgra(IntPtr bgra, int stride)` | Premultiplied BGRA, top row first, `stride >= 4 * width`. |
| `RenderBgraChanged(bgra, stride, int[] rects)` | Only what changed; 4 ints per box; returns the box count, -1 on failure. |
| `RenderD3D11(IntPtr texture)` | A view-sized B8G8R8A8 `ID3D11Texture2D`, on its device's immediate-context thread. |

Draw the picture with premultiplied-alpha blending (`ONE`, `INV_SRC_ALPHA`).

## Threads

From threads other than the view's: `PageRequest.Respond` and `Reject`, `FileRequest.Answer` and `Cancel`, the answers
of async functions, and the resource handler (which the DLL calls on its worker threads). Answers that arrive after
`Dispose` are dropped.

## `NativeApi`

`NativeApi` declares the functions of `yurba/embed/c.h` (see [YurbaEmbed: The C API](https://github.com/Yurba-Studio/yurba-embed/blob/main/docs/03-api.md#the-c-api))
for what `View` doesn't cover, every one up to API version 6. `NativeApi.ApiVersion` is the version the library was
written for.

Next: [Architecture](04-architecture.md).
