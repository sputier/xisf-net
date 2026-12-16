# Contributing to Eleris.XisfNet

Thank you for looking at the code. Bug reports, questions, and pull requests are welcome. By taking part you agree to the
[code of conduct](CODE_OF_CONDUCT.md), and your contribution is released under the [MIT license](LICENSE).

## Before you start

* A **bug**: open an issue with the smallest XISF file (or the code that builds it) that shows it. Use the bug template.
* A **security problem**: do not open an issue, see [SECURITY.md](SECURITY.md).
* A **new feature** or a change of behaviour: open an issue first, so that the design is agreed before the work is done.

## Build and test

You need the .NET 10 SDK.

```shell
dotnet build
dotnet test tests/Eleris.XisfNet.Tests -c Release
```

### Interoperability tests

The tests in `tests/Eleris.XisfNet.Tests/Interop` check the library against the reference Python implementation of XISF (the `xisf`
package) and python-lz4: files go both ways and are compared value for value. They need Python 3.12 or later and the pinned packages:

```shell
python -m venv .venv
.venv/bin/pip install -r tests/Eleris.XisfNet.Tests/Interop/requirements.txt   # Windows: .venv\Scripts\pip
XISFNET_PYTHON=.venv/bin/python dotnet test tests/Eleris.XisfNet.Tests -c Release --filter "FullyQualifiedName~Interop"
```

* `XISFNET_PYTHON` is the interpreter to run (default `python`).
* `XISFNET_SKIP_INTEROP=1` skips these tests. Without it, a missing interpreter or package makes them **fail** with a message that says
  what to install: they never pass silently. The `test` job of the CI skips them, the `interop` job runs them.
* The Python side is `Interop/xisf_interop.py`. When the packages are updated (dependabot proposes it), change the versions in
  `Interop/requirements.txt` and in [docs/compatibility.md](docs/compatibility.md) together.

### Writing tests

* **Helpers.** Build test files with the helpers that exist before writing new ones: `Seeds` (in `tests/Eleris.XisfNet.Fuzzing`, shared with
  the fuzzer: `Xml`, `Preamble`, `Monolithic`, `Save`, `Zlib`, `Noise` for seeded random bytes, `Interleave`, `Samples`) and `Raw` and
  `TempFolder` (in `tests/Eleris.XisfNet.Tests/TestSupport.cs`). A helper used by two test files goes there, not in a copy in each.
* **No wall-clock bounds.** A test never asserts that something takes less than a number of seconds: it fails on a busy machine.
  Compare two pieces of work of the same run with `Timing.AssertScales` (four times the size must not cost sixteen times as much) or
  `Timing.AssertNoMoreThan`; both take the best of several runs. Anything slower belongs to `benchmarks/`.
* **The guide runs.** Every C# example of `docs/` is between `<!-- example: name -->` markers, and a test of
  `tests/Eleris.XisfNet.Tests/Guide` holds the same code between `// example: name` and `// /example`, compiled and run; it fails when
  the two differ (`Guide.Check`), and `GuideCoverageTests` fails when an example has no test. Change both together. `tools/check_docs.py`
  refuses a C# block outside the markers.
* **No test code in the library.** A reference implementation or a counter that only tests use lives in the test project.

### Fuzzing

`tests/Eleris.XisfNet.Fuzzing` is the fuzzer of the reader. A short, deterministic campaign of it runs with the tests (`FuzzingTests`);
`XISFNET_FUZZ_INPUTS=20000` makes it longer. A change of the reader is worth a long campaign on all the cores:

```shell
dotnet build tests/Eleris.XisfNet.Fuzzing -c Release
tests/Eleris.XisfNet.Fuzzing/bin/Release/net10.0/Eleris.XisfNet.Fuzzing campaign --out fuzz --minutes 120
```

Each distinct finding lands in `fuzz/findings/<kind>-<hash>`, with its input. `minimize <folder>` shrinks the input and `repro <folder>`
runs it again. A fixed finding adds its minimised input to `Corpus/regressions` and a test that names the bug. The seeds of the Python
implementation are written by `python_seeds.py`. See [Reliability and limits](docs/reliability.md#fuzzing).

## What a pull request needs

* **Tests.** A change is finished when automated tests for it pass. A bug fix comes with a test that fails without it. For a
  codec or a parser, compare with a simple reference implementation, byte for byte or bit for bit.
* **Hostile input.** A damaged or forged file must fail with an `XisfException` (or a subclass) and nothing else, never with an index,
  overflow or out-of-memory error. A mistake of the calling code throws an `ArgumentException` (an argument refused) or an
  `InvalidOperationException` (a call the object cannot serve as it is). The rule and the table of exceptions are in
  [Reliability and limits](docs/reliability.md#errors); each public method lists its exceptions in its XML documentation.
* **Documentation.** Public members have XML documentation, with every parameter and type parameter. Update the guide in `docs/` when
  the behaviour changes. The API reference (`docs/api`) is generated from the XML documentation: run
  `dotnet run -c Release --project tools/DocGen` after changing a public member, and commit the result. The documentation is checked by
  the continuous integration (`dotnet run -c Release --project tools/DocGen -- --check`, then `pip install -r docs/requirements.txt`,
  `python tools/check_docs.py` and `mkdocs build --strict`).
* **Compatibility.** A minor version only adds to the API: once a version is published, package validation compares the package with it.
  Say in the pull request when a change of behaviour is intended.
* **Changelog.** Add a line to the "Unreleased" section of [CHANGELOG.md](CHANGELOG.md).

## Style

The code follows the style of the file it is in (see `.editorconfig`). Text files use LF line endings (see `.gitattributes`). Commit
messages are in English: a short summary line, then a paragraph that says why.

## Releases

Maintainers only: [RELEASING.md](RELEASING.md).
