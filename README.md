# Eleris.XisfNet

A pure managed .NET library (net10.0, no dependency) to read and write **XISF** (Extensible Image Serialization Format) files, the image
format of PixInsight, monolithic and distributed, with all standard codecs.

The project is at its beginning: the repository is set up and the API is not available yet. Nothing is published on NuGet.

```shell
dotnet add package Eleris.XisfNet   # once a version is published
```

## Documentation

The documentation is in [`docs/`](docs/index.md). It is plain Markdown, so it reads as is on GitHub and builds into a site with
[MkDocs](https://www.mkdocs.org/).

```shell
pip install -r docs/requirements.txt
python tools/check_docs.py      # format, links and anchors of the Markdown
mkdocs build --strict           # the site, in site/
```

## Repository layout

| Path | Content |
|---|---|
| `src/Eleris.XisfNet` | the library |
| `tests/Eleris.XisfNet.Tests` | xUnit tests |
| `docs/` | the documentation |
| `tools/` | Python scripts: `check_docs.py` (Markdown checks), `changelog_notes.py` and `verify_package.py` (release) |

```shell
dotnet build -c Release
dotnet test -c Release
```

## Contributing and security

Issues and pull requests are welcome: see [CONTRIBUTING.md](CONTRIBUTING.md) and the [code of conduct](CODE_OF_CONDUCT.md). A security problem is
reported privately, as [SECURITY.md](SECURITY.md) explains.

## License

Eleris.XisfNet is released under the [MIT license](LICENSE). The NuGet package is `Eleris.XisfNet`; [RELEASING.md](RELEASING.md) describes how a version is published.
