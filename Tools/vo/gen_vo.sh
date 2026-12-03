#!/usr/bin/env bash
# Sinh giọng thuyết minh bằng Edge-TTS từ Assets/_Project/Resources/VO/lines.txt.
#   bash Tools/vo/gen_vo.sh            # chỉ câu mới / câu đã sửa
#   bash Tools/vo/gen_vo.sh intro_01   # một câu (luôn sinh lại)
#   FORCE=1 bash Tools/vo/gen_vo.sh    # sinh lại hết
# Giọng bản D (2026-10-27, tăng tốc lên -12 % cùng ngày): NamMinh chậm 12 %, trầm 12 Hz, rồi epic.py "hall" (vang đại điện, đầy trầm, nén).
# FX=none để bỏ hậu kỳ. Cần uv (uvx tự tải edge-tts, uv run tự tải pedalboard), chạy qua mạng.
# Dịch vụ hay trả "No audio" ngẫu nhiên — tự thử lại.
set -u
VOICE="${VOICE:-vi-VN-NamMinhNeural}"
RATE="${RATE:--12%}"
PITCH="${PITCH:--12Hz}"
FX="${FX:-hall}"
HERE="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"
LINES="$ROOT/Assets/_Project/Resources/VO/lines.txt"
OUT="$ROOT/Assets/_Project/Resources/VO"
HASHES="$HERE/.hashes"
RAW="$HERE/.raw"
ONLY="${1:-}"
mkdir -p "$OUT" "$RAW"; touch "$HASHES"

made=0; failed=0
while IFS=$'\t' read -r id text; do
  id="${id%$'\r'}"; text="${text%$'\r'}"
  [[ -z "$id" || "$id" == \#* || -z "$text" ]] && continue
  [[ -n "$ONLY" && "$id" != "$ONLY" ]] && continue
  hash=$(printf '%s|%s|%s|%s|%s' "$VOICE" "$RATE" "$PITCH" "$FX" "$text" | sha1sum | cut -c1-40)
  mp3="$OUT/$id.mp3"
  if [[ -z "$ONLY" && -z "${FORCE:-}" && -s "$mp3" ]] && grep -qx "$id	$hash" "$HASHES"; then continue; fi

  raw="$RAW/$id.mp3"
  rm -f "$raw"
  for try in 1 2 3 4 5 6; do
    uvx edge-tts --voice "$VOICE" "--rate=$RATE" "--pitch=$PITCH" --text "$text" --write-media "$raw" >/dev/null 2>&1
    [[ -s "$raw" ]] && break
    sleep $try
  done

  ok=0
  if [[ -s "$raw" ]]; then
    if [[ "$FX" == none ]]; then cp "$raw" "$mp3" && ok=1
    else uv run --quiet --with pedalboard python -I "$HERE/epic.py" "$raw" "$mp3" "$FX" && [[ -s "$mp3" ]] && ok=1
    fi
  fi

  if (( ok )); then
    grep -v "^$id	" "$HASHES" > "$HASHES.tmp"; echo "$id	$hash" >> "$HASHES.tmp"; sort "$HASHES.tmp" > "$HASHES"; rm "$HASHES.tmp"
    echo "ok   $id"; made=$((made+1))
  else
    echo "FAIL $id"; failed=$((failed+1))
  fi
done < "$LINES"
echo "Xong: $made câu, lỗi $failed."
(( failed == 0 ))
