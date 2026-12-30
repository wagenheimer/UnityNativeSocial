# Contributing

Bug reports, fixes and documentation are welcome.

## Report a bug

[Open an issue](https://github.com/wagenheimer/UnityNativeSocial/issues/new/choose) with the Unity version, the package version, the store
and the log. For sign-in problems, add the output of `NativeSocial.GetAndroidDiagnostics()` or `NativeSocial.GetAppleDiagnostics()`. Remove
player ids first.

## Change the code

1. Fork and clone the repository.
2. In the `Packages/manifest.json` of a Unity project, point to your copy: `"com.wagenheimer.nativesocial": "file:C:/path/to/UnityNativeSocial"`.
3. Make the change. [AGENTS.md](AGENTS.md) explains the structure and the rules. They apply to people too.
4. Compile for every platform, without opening Unity:

   ```bash
   Tools~/compile-check.sh "C:/path/to/your/UnityProject"
   ```

5. Run the EditMode tests: add `"testables": ["com.wagenheimer.nativesocial"]` to the manifest and open **Window > General > Test Runner**.
6. Open a pull request that says what you tested, and on which store or device.

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org). `feat:` makes a minor version and the rest a patch.
Leave the version and the changelog alone: the CI writes them.
