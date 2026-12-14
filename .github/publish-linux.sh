#!/usr/bin/env bash
set -euo pipefail
[[ "$GITHUB_ACTIONS" == true && "$GITHUB_REF_TYPE" == tag ]]
(cd artifacts/releases && sha256sum -c *.tar.gz.sha256)
mkdir portable
tar -xzf artifacts/releases/*-linux-x64.tar.gz --strip-components=1 -C portable
test -x portable/OmniSliv
test -x portable/resources/backend/OmniDesk.Backend

git lfs install --local
git config user.name 'github-actions[bot]'
git config user.email '41898282+github-actions[bot]@users.noreply.github.com'
ref=refs/heads/portable-linux
parent=()
if [[ -n "$(git ls-remote origin "$ref")" ]]; then
  git fetch origin "$ref"
  parent=(-p "$(git rev-parse FETCH_HEAD)")
fi
export GIT_INDEX_FILE="$RUNNER_TEMP/portable-linux.index"
git read-tree --empty
git add -f -- .gitattributes portable
tree=$(git write-tree)
commit=$(git commit-tree "$tree" "${parent[@]}" -m "Publish OmniSliv $GITHUB_REF_NAME Linux x64")
unset GIT_INDEX_FILE
git push origin "$commit:$ref"
