# After the Fire

See README.md for the game and how the code is laid out.

## Deploying

`Tools/Deploy/deploy.sh` puts the last commit online for Mac, for everybody, at https://download.522.games/After-the-Fire-mac.zip.
Run it when August asks for a deploy, or agrees to one you suggest. Commit first: it leaves out edits that are not committed.
It takes a few minutes, so run it in the background. It is done when it prints "Online". To go back:
`Tools/Deploy/deploy.sh <older commit>`.

`Tools/Deploy/deploy_windows.sh` does the same for Windows (https://download.522.games/After-the-Fire-windows.zip), also on the
Mac. The two are deployed separately. The Mac cannot try the Windows version: have it tried on August's Windows PC after.
Never build on GitHub Actions: it costs too much.

The version from 2022 on itch.io stays as it is. It is the tag `itch-2022`.
