# nmdbx

.NET bindings for [libmdbx](https://libmdbx.dqdkfa.ru), a fast, compact, embedded transactional key-value database.

Targets .NET 10 and ships native libmdbx builds for `linux-x64`, `linux-arm64`, `win-x64`, `win-arm64` and `osx-arm64`.

```
dotnet add package nmdbx
```

Package versions follow libmdbx: `0.15.0.N` is the N-th release of the bindings over libmdbx 0.15.0.

## Other .NET bindings for libmdbx

- [mdbx.NET](https://github.com/wangjia184/mdbx.NET): the oldest binding, published on NuGet as [`mdbx.NET`](https://www.nuget.org/packages/mdbx.NET); not updated since 2018.
- [Libmdbx.Net](https://github.com/igor-sidorovich/Libmdbx.Net)
- [libmdbx-dotnet](https://github.com/Mithril-mine/libmdbx-dotnet): P/Invoke bindings with a high-level API (documentation in Russian).

## License

[Apache License 2.0](LICENSE.txt), the same as libmdbx. The package includes libmdbx binaries; see [NOTICE.txt](NOTICE.txt) for its notice.
