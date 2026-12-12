extends RefCounted

const CARDS := {
	"echo": ["Afterbeat", "Repeat each dive a moment later. The second thump lands where you left it."],
	"seed": ["Thistle volley", "Each landing sends three seeds hunting for the nearest shadows."],
	"storm": ["Fork lightning", "A gold dive jumps between five nearby enemies."],
	"drift": ["Frost pocket", "Every dive freezes a wide patch, slowing even a charging ram."],
	"pull": ["Undertow", "Draw the crowd in at the crest of every jump."],
	"giant": ["Seven leagues", "All thumps reach 35% farther. Even soft landings strike twice as hard."],
	"heart": ["Wild honey", "Grow two more hearts and refill them all."],
	"shell": ["Hollow reed", "A dive turns nearby red shots into homing seeds."],
	"crown": ["Sun crown", "Gold dives hit twice as hard. Dive while moving to shatter shots."],
	"flare": ["Puffball", "Each defeated shadow bursts, hurting its neighbors."],
	"drum": ["Drumroll", "Each hit in a landing streak adds damage, up to five."],
	"rush": ["Headlong", "A gold dive gives you a moment of protection after landing."]
}
const TUNES := ["Clear voice", "Thistle", "Undertow", "Deep winter", "Duet"]
const COST := [0, 1, 4, 7]
const GIFTS := ["", "seed", "pull", "crown"]
const DETAILS := [
	"One extra heart",
	"Begin with homing seeds",
	"Begin with a pull at the crest",
	"Double gold damage  /  Fiercer night",
	"An owlet circles you, clipping shadows"
]
var friend := false
var voices := 0
var wins := 0
var attempts := 0
var record := 0
var tune := 0
var muted := false
var notes := []
var options := []


func _init():
	var file := ConfigFile.new()
	file.load("user://burrow.cfg")
	for prop in ["voices", "wins", "attempts", "record", "tune", "muted", "friend"]:
		set(prop, file.get_value("pip", prop, get(prop)))


func save():
	var file := ConfigFile.new()
	for prop in ["voices", "wins", "attempts", "record", "tune", "muted", "friend"]:
		file.set_value("pip", prop, get(prop))
	file.save("user://burrow.cfg")


func cycle(by: int):
	var choices := range(available())
	if friend:
		choices.append(4)
	tune = choices[posmod(choices.find(tune) + by, choices.size())]


func available():
	return COST.filter(func(n): return n <= voices).size()


func offer():
	var pool := CARDS.keys().filter(func(key): return not notes.has(key))
	pool.shuffle()
	options = pool.slice(0, 3)


func message(bell: int) -> String:
	var lines := [
		["“Pip? Is that you?”", "“Wake up, Kit. It’s your sister.”", "“Give three calls back to the owl, Pip.”"],
		[
			"“There’s earth in my tea again.”",
			"“Pip! I’ve been practising. Listen.”",
			"“Mind the red circles. Run!”"
		],
		[
			"“One knock for a story, two for a song.”",
			"“Mum says you’re waking the whole hill.”",
			"“I think the owl is waiting for a reply.”"
		]
	]
	return lines[attempts % 3][bell - 1]


func letter(win: bool, rung: int, kills: int) -> String:
	if win:
		return [
			"“Pip? That last thump knocked the spoons off the wall. Do it again.”   — Mum",
			"“I heard a fourth knock. I think the owl was answering.”   — Kit",
			"“We left the latch up. Even for the owl.”   — Mum"
		][mini(wins, 2)]
	if rung == 3:
		return "“See the pink notes? Dive on gold to sing them back.”   — Kit"
	if rung > 0:
		return "“Two taps for yes. Three for more soup. Are you warm up there?”   — Mum"
	if kills >= 8:
		return "“I felt the roots hum. Land by a blue flower so I can hear you.”   — Mum"
	return "“Try a little higher, Pip. Wait for the gold, then thump.”   — Mum"
