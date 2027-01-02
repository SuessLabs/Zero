# Zero IDE Add-in Store

[Browse the feeds](https://suesslabs.github.io/Zero/) or copy the [Stable feed URL](https://suesslabs.github.io/Zero/Stable/win64/1.0/main.mrep) into Extension Repository Manager.

## Rules for Publishing

1. Plugin _**MUST**_ be Open Source - _for early validation_
2. Must have an Issue created describing it, followed by a Pull Request
   * Issue includes: Title, Description, Author Name(s) / Company Name, Category Name, Link to Source Code on GitHub, Copyright info
   * If another Add-in exists for the same purpose, attempt to help make the existing one better.
3. Approved by Zero IDE authors.
   * Zero IDE's authors can reject an add-in at any time without notice.

## Publishing Plan

1. Keep one JSON array per IDE compatibility version in [registry](registry). Use the root add-in version from `Zero.Ide.addin.xml`, independent of the IDE release and package versions. Add `1.1.json` containing `[]` to open the next revision and retain `1.0.json` for older clients.
2. Validate registrations on pull requests. The builder downloads public GitHub release assets, checks SHA-256 and package identity, and checks declared Zero.Ide dependencies against the feed version. Maintainers should review the publisher, code and binary provenance before merging. A matching hash alone cannot establish trust.
3. On master, GitHub Actions rebuilds the full site from scratch and publishes it to Pages. Each `{channel}/win64/{compatibility}/` has an independent Lite.Addins `main.mrep`. Nonempty feeds also have `root.mrep`, packages and any support files. A build failure leaves the previous deployment in place.

## Submit a Package

Upload the Lite.Addins `.mpack` to a public GitHub release with a simple tag and filename. Run `Get-FileHash .\Example.mpack -Algorithm SHA256`. Append a registration like this to the appropriate array, replacing the sample values.

```json
{
  "id": "Example",
  "version": "2.0",
  "channel": "Stable",
  "platform": "win64",
  "packageUrl": "https://github.com/example/demo/releases/download/v2/Example.mpack",
  "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
}
```

Use the full add-in ID without its version. Choose Stable, Beta or Alpha. Use a separate registration for each intended channel and compatibility version. Keep referenced assets available for future builds. Open a pull request with the source and release links.

## Website maintenance

Edit [index.html](website/index.html) for layout, [styles.css](website/css/styles.css) for appearance and [store.js](website/js/store.js) for catalog browsing. GitHub Actions copies the contents of [website](website) into the published site after the builder finishes. Keep generated files out of this folder.

The builder writes [catalog.json](https://suesslabs.github.io/Zero/catalog.json) at the site root. Its `feeds` array includes every channel, platform and compatibility combination, even when `packages` is empty. Feed `url` and package `downloadUrl` paths are relative to the site root. Package names, authors, descriptions and categories come from the verified package headers.

## Local verification

From the repository root with .NET 10 installed, run these commands in a fresh checkout.

```powershell
git clone https://github.com/SuessLabs/Lite.Addins.git vendor/Lite.Addins
git -C vendor/Lite.Addins checkout 1dd414c074952582d8099813698db8d169184754
dotnet run --project addins/tools/RepositoryBuilder -p:TargetFrameworks=net10.0 -- --self-test
dotnet run --project addins/tools/RepositoryBuilder -p:TargetFrameworks=net10.0 -- addins/registry _site
Copy-Item addins/website/* _site -Recurse -Force
python -m http.server 8000 --bind 127.0.0.1 --directory _site
```

Open [the preview](http://127.0.0.1:8000/) in your browser. The preview command uses Python 3. For website edits alone, repeat the copy command in another terminal and refresh the page. Use a fresh output directory for each catalog build.

To republish, run **Publish add-in store** on master. To roll back, revert the affected registration through a pull request.
