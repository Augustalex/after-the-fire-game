#!/bin/zsh
# Films shots of the trailer in a copy of the project: film.sh <copy> <folder for the pictures> <shot> [<shot> ...]
# The copy is made the first time. Two copies can film at the same time.
set -e
here=${0:A:h}
project=${here:h:h}
copy=${1:A}; folder=${2:A}; shift 2
version=$(sed -n 's/^m_EditorVersion: //p' $project/ProjectSettings/ProjectVersion.txt)
[[ -d $copy ]] || cp -Rc $project $copy
cp $here/Film.cs $copy/Assets/Scripts/
cp $here/TrailerShots.cs $copy/Assets/Editor/

# Every sound is written down as well.
cd $copy
grep -q Film.Note Assets/Story/Scripts/Sounds.cs ||
    sed -i '' 's/^        if (volume < .01f) return;/&\n        Film.Note(name, volume, pitch);/' Assets/Story/Scripts/Sounds.cs
sfx=$(grep -rl "class SfxManager" Assets --include=SfxManager.cs)
grep -q Film.Note $sfx ||
    sed -i '' 's/^            audioSource.PlayOneShot(audioClip, volume);/&\n            Film.Note(sfxName, volume, audioSource.pitch);/' $sfx
for file in $(grep -rl "SfxManager.Instance.audioSource.PlayOneShot(" Assets/Story); do
    sed -i '' 's/SfxManager.Instance.audioSource.PlayOneShot(/Film.OneShot(SfxManager.Instance.audioSource, /g' $file
done

mkdir -p $folder
ATF_FILM=$folder ATF_TAKES=${(j:,:)@} /Applications/Unity/Hub/Editor/$version/Unity.app/Contents/MacOS/Unity -batchmode \
    -projectPath $copy -runTests -testPlatform EditMode -testFilter TrailerShots \
    -testResults $folder/results.xml -logFile $folder/unity.log || true
grep -E "error CS|FILM |Failed: |Exception:" $folder/unity.log | sort | uniq -c | sort -rn | head -${LINES_SHOWN:-60}
python3 - $folder/results.xml <<'P'
import sys, xml.etree.ElementTree as E
for case in E.parse(sys.argv[1]).iter('test-case'):
    problem = case.find('.//message')
    print(case.get('name'), case.get('result'), case.get('duration')[:6], (problem.text or '')[:400] if problem is not None else '')
P
