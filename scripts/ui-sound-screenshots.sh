#!/usr/bin/env bash
# Scripted-input test for sound (issue #386). Sound cannot be seen, so this checks what played (the sound
# counters in the UI print line) and saves a screenshot of each scene:
#  1. The town in the rain: every worker made automatic (Shift+J), so they chop, dig, quarry and build; the rain,
#     wind and work strokes are heard; the Sound button and F12 step the volume on, quiet, off and on.
#     The calm music plays and the town's bustle is heard.
#  2. A battle (as in ui-combat-screenshots.sh): blades, spears, clubs, bows, arrows and the fallen are heard, hits
#     differ by the armour they land on, the war horn sounds once for the attack, and the battle music rises.
#  3. A stone giant brought down among knights: its death roar, its body hitting the ground, and the music's triumph.
#  4. A great battle of 60 a side (filmed too with RECORD=1): the roar of the host, the climax of the music, the blows thinned to what can be
#     heard (no more than 40 voices at once), and the music crashing in as the armies meet.
#  And the music itself: two minutes of it written offline through a made-up battle (--music-demo) and checked: no
#  clipping, and louder in the fight than in the quiet. It is kept as OUT_DIR/music-demo.wav to listen to.
# With RECORD=1 the battle is also filmed with Godot's movie writer (slow: several minutes) and its sound track
# is saved as OUT_DIR/ui-sound-battle.wav and checked: not silent, and never clipping.
# Usage: [RECORD=1] scripts/ui-sound-screenshots.sh [OUT_DIR]
set -euo pipefail
OUT="$(realpath -m "${1:-screenshots/ui}")"
mkdir -p "$OUT"
cd "$(dirname "$0")/.."
dotnet build game/Game.csproj -v q -nologo >/dev/null
[ -d game/.godot ] || godot --headless --path game --import >/dev/null 2>&1 || true

fail() { echo "UI sound test failed: $1" >&2; exit 1; }
field() { [[ "$1" =~ (^| )$2=([^ ]+) ]] && echo "${BASH_REMATCH[2]}"; }
# How many times one kind of sound played, from a sound_kinds list such as SwordClash:3,Death:1.
kind() { local list; list="$(field "$1" sound_kinds)"; [[ ",$list," =~ ,$2:([0-9]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }
loop() { local list; list="$(field "$1" loops)"; [[ ",$list," =~ ,$2:([0-9.]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }
music() { local list; list="$(field "$1" music)"; [[ ",$list," =~ ,$2:([0-9.]+), ]] && echo "${BASH_REMATCH[1]}" || echo 0; }
above() { awk -v a="$1" -v b="$2" 'BEGIN { exit !(a > b) }'; }

# 1. Seed 1234, west start: town hall at 128..134 x 381..387 with the starting units south of it, in the rain.
STEPS="
wait 20
camera 131,389 45 55 22
wait 5
key shift+j
key plus*2
ticks 700
wait 60
print
shot $OUT/ui-sound-town.png
clickui sound_button
wait 2
print
key f12
wait 2
print
key f12
wait 2
print
"
LOG="$OUT/ui-sound-town.log"
xvfb-run -a -s "-screen 0 1600x900x24" \
  godot --path game --rendering-driver opengl3 -- --sound=on --daynight --weather=rain --input="$STEPS" 2>&1 | grep -E "^(UI|Saved|Screenshot|Sound bank)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 4 ] || fail "expected 4 UI lines in the town, got ${#UI[@]}"
grep -q '^Sound bank made' "$LOG" || fail "the sound bank was not made"
# The music's layers mixed together at full volume stay under full scale.
peak="$(grep -o 'all together [0-9.]*' "$LOG" | awk '{print $3}')"
above 0.98 "${peak:-9}" || fail "the music's layers clip together: $peak"
work=$(( $(kind "${UI[0]}" Chop) + $(kind "${UI[0]}" Pick) + $(kind "${UI[0]}" Dig) + $(kind "${UI[0]}" Hammer) ))
[ "$work" -ge 5 ] || fail "workers were not heard at work: ${UI[0]}"
above "$(loop "${UI[0]}" Rain)" 0.2 || fail "no rain heard: ${UI[0]}"
above "$(loop "${UI[0]}" Wind)" 0.05 || fail "no wind heard: ${UI[0]}"
above 0.05 "$(loop "${UI[0]}" Birds)" || fail "birds sing in the rain: ${UI[0]}"
[ "$(field "${UI[0]}" sound)" = on ] || fail "sound not on: ${UI[0]}"
above "$(music "${UI[0]}" Calm)" 0.2 || fail "no calm music in the town: ${UI[0]}"
above 0.05 "$(music "${UI[0]}" Battle)" || fail "battle music in a quiet town: ${UI[0]}"
above "$(loop "${UI[0]}" Town)" 0.02 || fail "the town is not heard: ${UI[0]}"
[ "$(field "${UI[1]}" sound)" = quiet ] || fail "the Sound button did not make it quiet: ${UI[1]}"
[ "$(field "${UI[2]}" sound)" = off ] || fail "F12 did not turn it off: ${UI[2]}"
[ "$(field "${UI[3]}" sound)" = on ] || fail "F12 did not turn it back on: ${UI[3]}"

# 2. The battle: with --battle=16 your army stands at x 253..254, z 409..423, the enemy's at x 266..267.
STEPS="
wait 20
camera 260,416 0 55 22
wait 5
dragworld 248,g,406 257,g,427
wait 2
clickworld 274,g,420 right ctrl
ticks 200
print
shot $OUT/ui-sound-battle.png
"
MOVIE=()
if [ "${RECORD:-0}" = 1 ]; then MOVIE=(--write-movie "$OUT/ui-sound-battle.avi" --fixed-fps 30); fi
LOG="$OUT/ui-sound-battle.log"
xvfb-run -a -s "-screen 0 1280x720x24" \
  godot --path game --rendering-driver opengl3 "${MOVIE[@]}" -- --sound=on --trees=1 --focus=260,416 --battle=16 --input="$STEPS;quit" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line in the battle, got ${#UI[@]}"
blows=$(( $(kind "${UI[0]}" SwordClash) + $(kind "${UI[0]}" SpearThrust) + $(kind "${UI[0]}" Crush) + $(kind "${UI[0]}" ShieldBlock) ))
hits=0
for w in Slash Stab Crush Arrow; do for a in Plate Mail Flesh; do hits=$(( hits + $(kind "${UI[0]}" "$w$a") )); done; done
[ $(( blows + hits )) -ge 10 ] || fail "too few blows heard: ${UI[0]}"
# Blows on units are heard by weapon and armour: at least two different kinds of armour answer.
armours=0
for a in Plate Mail Flesh; do n=0; for w in Slash Stab Crush Arrow; do n=$(( n + $(kind "${UI[0]}" "$w$a") )); done; [ "$n" -gt 0 ] && armours=$(( armours + 1 )); done
[ "$armours" -ge 2 ] || fail "hits do not differ by armour: ${UI[0]}"
# The music has risen with the fight: the battle layer up, the calm one down.
above "$(music "${UI[0]}" Battle)" 0.2 || fail "the battle music did not rise: ${UI[0]}"
above 0.2 "$(loop "${UI[0]}" Birds)" || fail "the birds sang on over the battle: ${UI[0]}"
[[ "$(field "${UI[0]}" stingers)" == *Clash* ]] || fail "the music did not crash in as the armies met: ${UI[0]}"
above 0.3 "$(music "${UI[0]}" Calm)" || fail "the calm music played on through the battle: ${UI[0]}"
[ "$(kind "${UI[0]}" BowRelease)" -ge 3 ] || fail "no bows heard: ${UI[0]}"
[ "$(kind "${UI[0]}" Death)" -ge 3 ] || fail "nobody heard falling: ${UI[0]}"
[ "$(kind "${UI[0]}" Alarm)" -ge 1 ] && [ "$(kind "${UI[0]}" Alarm)" -le 2 ] || fail "the war horn did not sound once: ${UI[0]}"

# 3. A stone giant brought down: its roar as it is struck dead, its body hitting the ground, the music's triumph.
STEPS="
wait 10
spawn stone_giant 166,409 1 7
spawn knight 163,409 4 0
spawn knight 169,409 4 0
spawn knight 166,406 4 0
key escape
camera 166,409 35 40 22
ticks 50
killboss
ticks 90
print
"
LOG="$OUT/ui-sound-boss.log"
xvfb-run -a -s "-screen 0 1280x720x24" \
  godot --path game --rendering-driver opengl3 -- --test-mode --hud=off --sound=on --input="$STEPS;quit" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line for the boss, got ${#UI[@]}"
[ "$(kind "${UI[0]}" BossDeath)" -ge 1 ] || fail "the giant did not roar as it was struck dead: ${UI[0]}"
[ "$(kind "${UI[0]}" BossThud)" -ge 1 ] || fail "the giant's body was not heard hitting the ground: ${UI[0]}"
[[ "$(field "${UI[0]}" stingers)" == *Triumph* ]] || fail "the music did not mark the giant's fall: ${UI[0]}"

# 4. A great battle, 60 a side.
STEPS="
wait 20
camera 260,416 0 65 22
wait 5
charge 0 250,416 272,416
charge 1 270,416 248,416
ticks 160
print
shot $OUT/ui-sound-great-battle.png
"
MOVIE=()
if [ "${RECORD:-0}" = 1 ]; then MOVIE=(--write-movie "$OUT/ui-sound-great-battle.avi" --fixed-fps 30); fi
LOG="$OUT/ui-sound-great-battle.log"
xvfb-run -a -s "-screen 0 1280x720x24" \
  godot --path game --rendering-driver opengl3 "${MOVIE[@]}" -- --sound=on --trees=1 --focus=260,416 --battle=60 --input="$STEPS;quit" 2>&1 | grep -E "^(UI|Saved|Screenshot)" | tee "$LOG"
mapfile -t UI < <(grep '^UI ' "$LOG")
[ "${#UI[@]}" -eq 1 ] || fail "expected 1 UI line in the great battle, got ${#UI[@]}"
[ "$(field "${UI[0]}" voices_peak)" -le 40 ] || fail "more voices than there are: ${UI[0]}"
[ "$(field "${UI[0]}" fighters_near)" -ge 20 ] || fail "the great battle was not seen as one: ${UI[0]}"
above "$(loop "${UI[0]}" Roar)" 0.05 || fail "no roar of the host in the great battle: ${UI[0]}"
above "$(music "${UI[0]}" Climax)" 0.1 || fail "the music did not reach its height in the great battle: ${UI[0]}"

# The music alone, through a made-up battle.
DEMO="$(godot --headless --path game -- --music-demo="$OUT/music-demo.wav" 2>&1 | grep '^Music demo')"
echo "$DEMO"
[[ "$DEMO" =~ clipped\ 0$ ]] || fail "the music clips: $DEMO"
python3 -I - "$OUT/music-demo.wav" <<'EOF2' || fail "the music does not rise with the fight"
import array, math, sys, wave
w = wave.open(sys.argv[1]); a = array.array('h', w.readframes(w.getnframes())); r = w.getframerate()
def rms(f, t): seg = a[f * r:t * r]; return math.sqrt(sum(x * x for x in seg) / len(seg))
calm, fight = rms(2, 12), rms(56, 72)
print(f"music demo: calm rms {calm:.0f}, at the height of the fight {fight:.0f}")
sys.exit(0 if fight > calm * 1.6 else 1)
EOF2

if [ "${RECORD:-0}" = 1 ]; then
  for name in ui-sound-battle ui-sound-great-battle; do
    ffmpeg -y -loglevel error -i "$OUT/$name.avi" -vn -ac 1 "$OUT/$name.wav"
    rm -f "$OUT/$name.avi"
    python3 -I - "$OUT/$name.wav" <<'EOF' || fail "the sound track of $name is silent or clips"
import array, math, sys, wave
w = wave.open(sys.argv[1])
a = array.array('h', w.readframes(w.getnframes()))
rate = w.getframerate()
loudest = 0
for s in range(0, len(a), rate):
    seg = a[s:s + rate]
    rms = math.sqrt(sum(x * x for x in seg) / len(seg))
    peak = max(abs(x) for x in seg)
    clipped = sum(1 for x in seg if abs(x) >= 32700)
    loudest = max(loudest, rms)
    print(f"{sys.argv[1].split('/')[-1]} second {s // rate}: rms {rms:.0f} peak {peak} clipped {clipped}")
    if clipped > 0: sys.exit(1)
sys.exit(0 if loudest > 1500 else 1)
EOF
  done
fi
echo "UI sound test OK: $OUT"
