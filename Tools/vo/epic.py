# epic.py <in.mp3> <out.mp3> <preset: hall|temple>
import sys
from pedalboard import Pedalboard, HighpassFilter, LowShelfFilter, PeakFilter, Compressor, Reverb, Gain, Limiter
from pedalboard.io import AudioFile

src, dst, preset = sys.argv[1], sys.argv[2], sys.argv[3]
with AudioFile(src) as f:
    audio, sr = f.read(f.frames), f.samplerate

# Giọng chắc, ấm hơn: cắt rung thấp, đẩy dải trầm 120-180 Hz, thêm độ "sáng" ở 3 kHz cho rõ chữ, nén cho đều.
chain = [
    HighpassFilter(70),
    LowShelfFilter(cutoff_frequency_hz=160, gain_db=5.0),
    PeakFilter(cutoff_frequency_hz=3000, gain_db=2.0, q=1.0),
    Compressor(threshold_db=-20, ratio=3.0, attack_ms=8, release_ms=120),
]
if preset == "hall":      # đại điện: vang vừa, đuôi dài
    chain.append(Reverb(room_size=0.55, damping=0.5, wet_level=0.16, dry_level=0.9, width=1.0))
else:                     # đền cổ / hang đá: vang dày hơn
    chain.append(Reverb(room_size=0.8, damping=0.35, wet_level=0.24, dry_level=0.85, width=1.0))
chain += [Gain(2.0), Limiter(threshold_db=-1.0)]

out = Pedalboard(chain)(audio, sr)
# Reverb đổi mono -> cần giữ số kênh như nguồn khi ghi.
with AudioFile(dst, "w", sr, out.shape[0]) as f:
    f.write(out)
