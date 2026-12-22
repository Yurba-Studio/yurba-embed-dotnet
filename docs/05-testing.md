# Testing

Build `yurba-embed.dll` (see [Building](02-building.md)), then:

```
cd tests
dotnet run -c Release
```

This builds `src` too and copies `yurba-embed.dll` and the CRT DLLs next to the test program, which loads a page from
a C# resource handler. It prints `PASS` or `FAIL` per check and exits with 0 when all passed.

It checks, on the real DLL:

- the DLL's API version, JSON parsing and writing, .NET objects and `byte[]` as JSON;
- the title, `Loaded`, messages with Cyrillic and emoji, a request answered from C#;
- the resource handler on worker threads, surviving a garbage collection;
- C# functions: synchronous, returning objects, async, throwing, unknown, void, bytes both ways;
- `Send` with a .NET object, typing into a field;
- rendering into memory and "nothing changed" afterwards, a disposed view throwing.
