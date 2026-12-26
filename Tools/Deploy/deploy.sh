#!/bin/zsh
# Puts the game online for Mac: https://download.522.games/After-the-Fire-mac.zip, the address 522.games links to.
#   Tools/Deploy/deploy.sh            the last commit
#   Tools/Deploy/deploy.sh <commit>   another one, to go back
# Builds in a copy, so edits that are not committed stay out and Unity may stay open. Signs the game as 522 Software AB,
# has Apple approve it, plays the opening without a window, uploads it, downloads it again and compares. Stops
# at the first problem; until the upload, players keep the version they have. Everything it needs is on August's Mac:
# the "Developer ID Application" certificate, a notarytool login in the keychain, and `npx wrangler login` for Cloudflare.
set -e -o pipefail
NAME="After the Fire"; ZIP=After-the-Fire-mac.zip
ID="Developer ID Application: 522 Software AB (BC5MFJBS2H)"
PROFILE=${NOTARY_PROFILE:-oversiege-notary}
step() { print -P "%B== $1%b" }

tools=${0:A:h}; repo=${tools:h:h}; commit=$(git -C $repo rev-parse --short "${1:-HEAD}^{commit}")
work=$(mktemp -d); trap 'rm -rf "${work:?}"' EXIT
step "Copying $commit: $(git -C $repo log -1 --format=%s $commit)"
cp -Rc $repo $work/game; cd $work/game; rm -rf Temp
git checkout -q --force --detach $commit; git clean -fdq

step "Building"
version=$(awk '/^m_EditorVersion:/{print $2}' ProjectSettings/ProjectVersion.txt)
app="$work/$NAME.app"
"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity" -batchmode -quit -nographics -projectPath $PWD \
  -executeMethod BuildScript.Mac -buildOutput $app -logFile $work/unity.log ||
  { grep -E "error|Error" $work/unity.log | sort -u | head -20; exit 1 }
plutil -replace CFBundleIdentifier -string software.522.afterthefire "$app/Contents/Info.plist"
plutil -replace CFBundleVersion -string $(git rev-list --count HEAD) "$app/Contents/Info.plist"

step "Signing, and waiting for Apple"
sign() { codesign --force --options runtime --timestamp -s $ID "$@" 2>/dev/null }
# From the inside out: every library, then the game
for lib in $app/Contents/**/*.dylib $app/Contents/PlugIns/*.bundle; do sign $lib; done
sign --entitlements $tools/mac.entitlements $app
codesign --verify --deep --strict $app
ditto -c -k --keepParent $app $work/apple.zip
xcrun notarytool submit $work/apple.zip --keychain-profile $PROFILE --wait --no-progress | tee $work/apple.txt
grep -q "status: Accepted" $work/apple.txt
xcrun stapler staple -q $app
spctl -a $app

step "Playing the opening"
cd $work
ATF_BENCHMARK=$work/shots ATF_BENCHMARK_SECONDS=10 "$app/Contents/MacOS/$NAME" -batchmode -logFile $work/play.log
if grep "Exception" $work/play.log; then exit 1; fi
grep -A3 "BENCH result" $work/play.log

step "Uploading"
ditto -c -k --keepParent $app $ZIP
WRANGLER_HIDE_BANNER=true npx --yes wrangler@4 r2 object put 522-downloads/$ZIP --file $ZIP --content-type application/zip --remote
curl -fsS "https://download.522.games/$ZIP?$commit" -o online.zip
cmp $ZIP online.zip
step "Online: $commit at https://download.522.games/$ZIP"
