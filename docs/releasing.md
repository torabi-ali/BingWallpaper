# Prepare and publish a release

“Prepare the next release” means select a version, write the notes, build and test the installer,
then create a local release commit and annotated tag. Keep the candidate local until the user
asks to publish. A new version tag pushed to `origin` starts the
[Release workflow](../.github/workflows/release.yml) and can make the version available to the
in-app updater.

## 1. Select the release scope and version

1. Check the worktree and branches. Confirm that both remote URLs refer to
   `torabi-ali/DaywardGallery`. Fetch `origin/main` and compare the local and remote tags.

   ```powershell
   git status --short --branch
   git remote get-url origin
   git remote get-url --push origin
   git fetch origin --tags
   git ls-remote --tags --refs origin
   ```

2. Use the current `origin/main` as the base unless the user identifies another ref. Keep
   release edits on a local release branch. Use a separate worktree when the active
   worktree has unrelated edits. Check for an existing candidate for the same scope before
   starting a new one. Recheck its commit, notes, tag and validation before reusing it.
3. Check GitHub Releases for the latest stable release and any drafts. Review changes
   from the latest stable release tag to the candidate. For the first publication,
   review the candidate's history. Compare the project version with all local and
   remote stable tags and release versions. Compare version parts as numbers. An
   existing stable tag or draft reserves its version, including a tag whose release
   failed. If remote state is unavailable, prepare provisional notes and a provisional
   version and leave the tag pending.
4. Choose the bump from the changes unless the user supplied a version. Patch covers
   compatible fixes and maintenance. Minor covers compatible new features. Major covers
   breaking changes, such as an upgrade that cannot keep a supported configuration.
   Apply the bump to the highest reserved stable version and reset the lower parts
   when a higher part increases. An untagged project version already set for this
   release can be reused if it fits the changes. The selected version must be at least
   the project version and higher than every reserved stable version. Flag a conflict
   if the requested version fails these checks. Use three numeric parts without leading
   zeros, with a lowercase `v` only in the tag. Report the bump reason.

## 2. Prepare and validate the candidate

1. Set `<Version>` in [DaywardGallery.csproj](../src/DaywardGallery.csproj). Write
   `docs/release-notes/X.Y.Z.md` for the same version. Use the actual diff to describe
   user-visible changes and any upgrade steps. Use the
   [first release notes](release-notes/1.0.0.md) as a format example.
2. Use the .NET 10 SDK. Run the following checks from the repository root.

   ```powershell
   dotnet msbuild .\src\DaywardGallery.csproj -p:Configuration=Release -getProperty:Version
   dotnet build .\DaywardGallery.slnx
   dotnet build .\DaywardGallery.slnx -c Release
   dotnet test .\DaywardGallery.slnx -c Release --no-build
   git diff --check
   ```

3. Follow the [local publish steps](development.md#local-publish). Check that
   `DaywardGallery.exe` has the selected product version, the matching file version
   `X.Y.Z.0`, and the project metadata. Run the relevant
   [Windows smoke checks](smoke-checks.md) in a test profile and record any checks that
   still need that environment. Keep the installer and other build output out of Git.
4. Review the release diff, including the notes and the changes since the baseline. Fix
   failed automated checks before creating the tag. Commit the reviewed release files.
   Recheck that the tag name is available and that the commit contains the exact version
   and notes you verified. Set `$tag` to the selected tag and check that the annotated
   tag resolves to the release commit.

   ```powershell
   $tag = 'vX.Y.Z'
   $commit = git rev-parse HEAD
   git tag -a $tag $commit -m "Dayward Gallery $tag"
   git rev-parse "${tag}^{commit}"
   ```

5. Report the version and bump reason, the commit, the local tag, the release notes, the
   checks run, and any checks still needed before publication.

## 3. Publish when requested

1. Resolve the [public release review](public-release.md) requirements and complete the
   [installed app smoke checks](smoke-checks.md#installed-app) in a test profile before
   pushing the tag. Signing the release build before upload and SHA-256 calculation
   is tracked in [T-039](../TASKS.md#t-039-prepare-dayward-gallery-for-public-distribution).
2. Fetch `origin/main` again. Confirm the release commit is on it and that the intended
   diff, version, and notes are in that commit. If a squash or rebase changed the commit
   ID, verify the integrated release commit and repeat validation for it. If needed,
   replace only the local candidate tag you created for this release, after confirming
   that the tag has never been pushed. Treat published tags as permanent.
3. Recheck remote tags, GitHub Releases, and active release runs. If the tag already
   points to the intended commit on the remote, resume its existing run or verify the
   release. For a new push, confirm the version is still available and newer than any
   published stable version. Wait for any active release run, check again, then push
   only the verified tag.

   ```powershell
   git push origin "refs/tags/${tag}:refs/tags/${tag}"
   ```

4. Follow the Release workflow run for that tag through completion. Use
   [Verify the release](development.md#verify-the-release) to check that the latest stable
   release has the expected title, tag, reviewed notes and exactly one `DaywardGallery.exe`.
   Check its Authenticode signature, file version, size and SHA-256 digest. Verify
   download and update in the test profile. Report the workflow run and release URLs
   with the verification results.
5. Review the failed job and any existing draft or release before retrying. For a
   transient publication failure, rerun **Publish stable release** in the original run
   to reuse its tested artifact. If a published asset or tagged code needs a fix, merge
   the fix and use a new version and tag.
