extends RefCounted

var g
var fx
var night
var hero
var notes
var timers := []
var seeds := []
var bolts := []
var pulled := false
var wingbeat := 0.0


func _init(game):
	g = weakref(game)
	fx = game.fx
	night = game.night
	hero = game.hero
	notes = game.song.notes


func radius(power: int) -> float:
	return [1.45, 2.24, 3.25][power] * (1.35 if "giant" in notes else 1.0)


func hit(e, damage: int, origin: Vector2):
	if e.hp <= 0 or (e.kind == "owl" and night.flight > 0):
		return
	var game = g.get_ref()
	if game.mode != "play":
		return
	e.hp -= damage
	e.flash = 1.0
	if e.kind != "owl" and e.dash <= 0:
		e.kick = origin.direction_to(e.p) * 9
	if e.kind == "owl" and e.hp <= e.max_hp * .5 and not night.furious:
		night.break_away(game, e)
	if e.hp > 0:
		return
	e.body.queue_free()
	e.shadow.queue_free()
	night.enemies.erase(e)
	fx.burst(e.p, fx.SUN, 9)
	fx.harvest(e.p)
	game.audio.cue("pop", hero.chain)
	game.kills += 1
	game.charge += 1
	if "flare" in notes:
		timers.append([.095, e.p, 1.95, 2, fx.FIRE])
	if e.kind == "owl":
		game.finish(true)
	elif game.rung < 3 and game.charge in [game.need(), game.need() + game.BONUS]:
		game.audio.cue("seed" if game.charge == game.need() else "level")


func pulse(p: Vector2, r: float, damage: int, color: Color) -> int:
	var count := 0
	fx.ring(p, r, color)
	for e in night.enemies.duplicate():
		if p.distance_to(e.p) <= r + e.r * .65:
			hit(e, damage, p)
			count += 1
	return count


func nearest(p: Vector2, skip: Array):
	var dist := 10000.0
	var best
	for e in night.enemies:
		var d := p.distance_squared_to(e.p)
		if d < dist and e not in skip:
			dist = d
			best = e
	return best


func lightning(p: Vector2):
	var seen := []
	for i in 5:
		var e = nearest(p, seen)
		if e == null or p.distance_to(e.p) > 6.5:
			break
		seen.append(e)
		bolts.append([p, e.p, .22])
		hit(e, 2, p)
		p = e.p


func shoot(p: Vector2, count: int):
	for i in count:
		var obj = fx.grain(p, fx.ICE, .75)
		obj.scale = Vector3(.125, .13, .32)
		seeds.append({"p": p, "v": Vector2.from_angle(i * TAU / count) * 8, "life": 1.5, "obj": obj})


func orbit(t: float) -> Vector2:
	return hero.pos + Vector2.from_angle(t * 3) * 2.48


func tick(dt: float):
	var game = g.get_ref()
	if game.companion:
		wingbeat -= dt
		if wingbeat <= 0:
			var p := orbit(game.time)
			var target = nearest(p, [])
			if target and p.distance_to(target.p) < 1.55 + target.r:
				wingbeat = .24
				fx.burst(p, fx.ICE, 6)
				hit(target, 3, p)
	if hero.crest() and not pulled and "pull" in notes:
		pulled = true
		fx.ring(hero.pos, 6, fx.ICE, .21)
		for e in night.enemies:
			if e.kind != "owl" and hero.pos.distance_to(e.p) < 7:
				e.kick = e.p.direction_to(hero.pos) * 18
	for t in timers.duplicate():
		t[0] -= dt
		if t[0] <= 0:
			timers.erase(t)
			pulse(t[1], t[2], t[3], t[4])
	for b in bolts.duplicate():
		b[2] -= dt
		if b[2] <= 0:
			bolts.erase(b)
	for s in seeds.duplicate():
		s.life -= dt
		var target = nearest(s.p, [])
		if target and s.life < 1.38:
			s.v = s.v.lerp(s.p.direction_to(target.p) * 18, minf(dt * 20, 1))
			if s.p.distance_to(target.p) < target.r + .23:
				hit(target, 1, s.p)
				s.life = 0
		s.p += s.v * dt
		s.obj.position = fx.xyz(s.p, .75)
		s.obj.rotation.y = atan2(s.v.x, s.v.y)
		if s.life <= 0:
			s.obj.queue_free()
			seeds.erase(s)


func land(power: int):
	pulled = false
	var game = g.get_ref()
	var perfect := power == 2
	var damage := [1, 2, 4][power] as int
	if "drum" in notes:
		damage += mini(hero.chain, 5)
	if (perfect and "crown" in notes) or (power == 0 and "giant" in notes):
		damage *= 2
	var r := radius(power)
	var p: Vector2 = hero.pos
	var c: Color = fx.SUN if perfect else fx.MILK
	var hits := pulse(p, r, damage, c)
	if game.mode != "play":
		return
	fx.burst(p, c, 8 + power * 5, .65 + power * .34, .16)
	if perfect:
		fx.ring(p, r * .83, fx.MILK, .19)
		for b in night.pellets.duplicate():
			if b.call_id > 0 and b.p.distance_to(p) < r + .5:
				if night.answer(game, b):
					bolts.append([p, night.boss.p, .33])
				if game.mode != "play":
					return
				night.remove_ball(b)
		if "storm" in notes:
			lightning(p)
		if "rush" in notes:
			game.grace = maxf(game.grace, .26)
	if "seed" in notes:
		shoot(p, 3)
	if power > 0:
		if "shell" in notes or ("crown" in notes and perfect and hero.velocity.length() > 3):
			for b in night.pellets.duplicate():
				if b.call_id == 0 and b.p.distance_to(p) < r + 1:
					night.remove_ball(b)
					if "shell" in notes:
						shoot(b.p, 1)
		if "echo" in notes:
			timers.append([.38, p, r, damage, fx.ICE])
		if "drift" in notes:
			fx.ring(p, r * 1.9, fx.ICE, .52)
			for e in night.enemies:
				if p.distance_to(e.p) < r * 1.9:
					e.slow = 2
	hero.chain = hero.chain + 1 if hits > 0 else 0
	game.best = maxi(game.best, hero.chain)
	game.audio.cue("perfect" if perfect else "thump", hero.chain)
	if hits > 0:
		if perfect:
			game.grace = maxf(game.grace, .12)
		game.shake = .08 + power * .04
		game.freeze = .018 + power * .014
	for flower in game.flowers:
		if (
			not flower.awake
			and p.distance_to(flower.pos) < 2.12
			and game.charge >= game.need()
			and game.mode == "play"
		):
			game.ring(flower)
			break
