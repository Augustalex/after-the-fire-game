#!/bin/zsh
# Puts the game online for Windows: https://download.522.games/After-the-Fire-windows.zip. Runs on August's Mac, like
# deploy.sh, which does the Mac version.
#   Tools/Deploy/deploy_windows.sh            the last commit
#   Tools/Deploy/deploy_windows.sh <commit>   another one, to go back
# Builds in a copy, so edits that are not committed stay out and Unity may stay open. Uploads the game, downloads it again
# and compares. Stops at the first problem; until the upload, players keep the version they have. Needs Unity's "Windows
# Build Support (CoreCLR)" and `npx wrangler login`. The game is not signed. A Mac cannot run it: try it on Windows after.
set -e -o pipefail
NAME="After the Fire"; ZIP=After-the-Fire-windows.zip
step() { print -P "%B== $1%b" }

repo=${0:A:h:h:h}; commit=$(git -C $repo rev-parse --short "${1:-HEAD}^{commit}")
work=$(mktemp -d); trap 'rm -rf "${work:?}"' EXIT
step "Copying $commit: $(git -C $repo log -1 --format=%s $commit)"
cp -Rc $repo $work/game; cd $work/game; rm -rf Temp
git checkout -q --force --detach $commit; git clean -fdq
# What Unity made for Windows last time. Without it, compiling the shaders takes about ten minutes
cache=~/Library/Caches/after-the-fire-windows
if [[ -d $cache ]]; then rm -rf Library; cp -Rc $cache Library; fi

step "Building"
version=$(awk '/^m_EditorVersion:/{print $2}' ProjectSettings/ProjectVersion.txt)
out="$work/$NAME"; mkdir $out
"/Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity" -batchmode -quit -nographics -projectPath $PWD \
  -buildTarget Win64 -executeMethod BuildScript.Windows -buildOutput "$out/$NAME.exe" -logFile $work/unity.log ||
  { grep -E "error|Error" $work/unity.log | sort -u | head -20; exit 1 }
rm -rf "${cache:?}"; cp -Rc Library $cache
rm -rf $out/*DoNotShip(N) $out/*BackUpThisFolder*(N)
[[ -f "$out/$NAME.exe" && -f $out/UnityPlayer.dll ]]
# Unity leaves the name out of the file's properties when it builds on a Mac. Windows shows it in the task manager too
game=$(awk '/^  bundleVersion:/{print $2}' ProjectSettings/ProjectSettings.asset).0.$(git rev-list --count HEAD)
cat > $work/about.json <<J
{ "version": { "productName": "$NAME", "fileDescription": "$NAME", "companyName": "August, Jonas & Johan",
  "internalName": "$NAME", "originalFileName": "$NAME.exe", "fileVersion": "$game", "productVersion": "$game",
  "legalCopyright": "Made with Unity. (c) 2005-2026 Unity Technologies. All rights reserved." } }
J
npx --yes resedit-cli@3.1.1 "$out/$NAME.exe" $work/named.exe --definition $work/about.json
mv $work/named.exe "$out/$NAME.exe"

step "Uploading"
cd $work; ditto -c -k --norsrc --noextattr --keepParent $out $ZIP
WRANGLER_HIDE_BANNER=true npx --yes wrangler@4 r2 object put 522-downloads/$ZIP --file $ZIP --content-type application/zip --remote
curl -fsS "https://download.522.games/$ZIP?$commit" -o online.zip
cmp $ZIP online.zip
step "Online: $commit at https://download.522.games/$ZIP"
