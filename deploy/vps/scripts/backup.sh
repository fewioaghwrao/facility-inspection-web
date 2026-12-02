#!/usr/bin/env bash
# APIを一時停止する。実行前にA5M2等の直接書き込みも停止すること。
set -euo pipefail
cd "$(dirname "$0")/.."
[[ ${1:-} == --maintenance-window ]] || { echo 'usage: bash scripts/backup.sh --maintenance-window'; exit 1; }
dc=(docker compose -f compose.prod.yml)
# composeの解決済みマウントからデータ領域を取得（.envをシェルとして実行しない）
root=$("${dc[@]}" config --format json | python3 -c 'import json,sys,pathlib; v=json.load(sys.stdin)["services"]["api"]["volumes"]; print(pathlib.Path(next(x["source"] for x in v if x["target"]=="/srv/facility-inspection/photos")).parent)')
umask 077
id=$(date -u +%Y%m%dT%H%M%SZ)
started=$(date -u +%FT%TZ)
base="$HOME/backups/facility-inspection"
mkdir -p "$base"
out="$base/$id"
mkdir "$out"
status="$root/backup-status/$id"
mkdir -m 750 "$status"
# backup-status は setgid で API のグループへ継承される。
restart=0
finish() {
  rc=$?
  trap - EXIT
  if (( restart )); then "${dc[@]}" start api || rc=1; fi
  if (( rc != 0 )); then
    python3 - "$status" "$id" "$started" <<'PY'
import json,sys,datetime,pathlib
p,id,start=sys.argv[1:]
f=pathlib.Path(p)/'manifest.json'
f.write_text(json.dumps(dict(backupSetId=id,startedAtUtc=start,finishedAtUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),succeeded=False,message='Backup or API restart failed. See maintenance log.')))
f.chmod(0o640)
PY
  fi
  exit "$rc"
}
trap finish EXIT
if [[ -n $("${dc[@]}" ps --status running -q api) ]]; then
  restart=1
  "${dc[@]}" stop api
fi
"${dc[@]}" exec -T db pg_dump -U postgres -d facility_inspection_db -Fc > "$out/db.dump"
"${dc[@]}" exec -T db pg_restore -l < "$out/db.dump" >/dev/null
"${dc[@]}" exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d facility_inspection_db -c "COPY (SELECT storage_key, file_size, content_hash_sha256 AS sha256 FROM inspection_photos WHERE storage_state = 'Ready' ORDER BY storage_key) TO STDOUT WITH CSV HEADER" > "$out/photos-manifest.csv"
python3 - "$root/photos" "$out" "$id" "$started" <<'PY'
import pathlib,sys,csv,hashlib,json,datetime,re,zipfile
photos,out,id,start=sys.argv[1:]; photos=pathlib.Path(photos); out=pathlib.Path(out)
def sha(p):
    with p.open('rb') as f: return hashlib.file_digest(f,'sha256').hexdigest()
rows=list(csv.DictReader((out/'photos-manifest.csv').open()))
# Restore only DB-referenced Ready photos in existing local-backup format.
archive=out/'photos.zip'
with zipfile.ZipFile(archive,'w',compression=zipfile.ZIP_STORED) as z:
    for row in rows:
        k=row['storage_key']; assert re.fullmatch(r'[0-9a-f]{32}',k), 'invalid storage key'
        p=photos/'active'/k
        if p.is_symlink() or p.stat().st_size!=int(row['file_size']) or sha(p)!=row['sha256'].lower(): raise ValueError('photo missing or invalid: '+k)
        z.write(p,k)
with zipfile.ZipFile(archive) as z:
    if z.testzip() is not None: raise ValueError('invalid photo archive')
if not rows: archive.unlink()
db=out/'db.dump'
m=dict(backupSetId=id,startedAtUtc=start,finishedAtUtc=datetime.datetime.now(datetime.timezone.utc).isoformat(),succeeded=True,databaseFile=db.name,databaseBytes=db.stat().st_size,databaseSha256=sha(db),photoCount=len(rows),photoBytes=sum(int(r['file_size']) for r in rows),photoArchiveFile=archive.name if rows else None,photoArchiveBytes=archive.stat().st_size if rows else None,photoArchiveSha256=sha(archive) if rows else None,message=None)
(out/'manifest.json').write_text(json.dumps(m,indent=2))
PY
if (( restart )); then "${dc[@]}" start api; restart=0; fi
install -m 640 "$out/manifest.json" "$status/manifest.json"
echo "Backup created: $out (copy off-server and perform isolated restore test)"
