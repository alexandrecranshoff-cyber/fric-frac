extends SceneTree
## Témoins de la version Godot : parties complètes jouées par un pilote au hasard (graine fixe), chaque
## geste et chaque événement écrits sous une forme canonique, avec un relevé de l'état après chaque geste.
## La version Unity rejoue les mêmes parties et doit écrire exactement les mêmes lignes (Tests/Rules).
## godot --headless --path <copie du dépôt> -s temoins.gd -- sortie=<dossier> parties=8

const SKIP_KEYS := ["ranking"]


func canon(v) -> String:
	match typeof(v):
		TYPE_BOOL: return "true" if v else "false"
		TYPE_INT: return str(v)
		TYPE_FLOAT: return "%.6f" % v
		TYPE_STRING, TYPE_STRING_NAME: return "\"" + str(v) + "\""
		TYPE_VECTOR2I: return "[%d,%d]" % [v.x, v.y]
		TYPE_ARRAY, TYPE_PACKED_INT32_ARRAY:
			var parts := []
			for x in v:
				parts.append(canon(x))
			return "[" + ",".join(parts) + "]"
		TYPE_DICTIONARY:
			var names := []
			for k in v.keys():
				if not SKIP_KEYS.has(str(k)):
					names.append(str(k))
			names.sort()
			var parts := []
			for k in names:
				parts.append(k + ":" + canon(v[k]))
			return "{" + ",".join(parts) + "}"
		TYPE_NIL: return "null"
	return "?" + str(v)


func digest(state: GameState) -> String:
	var parts := []
	for p in state.pawns:
		parts.append("%d:%d:%d:%s:%d:%d:%s:%d:%d:%s:%d:%s:%d:%s:%s:%s:%d:%s" % [p.id, p.kind, p.status, canon(p.pos), p.side, p.ap,
			canon(p.loot), p.moved, p.stunned_turns, p.work_target, p.work_points, canon(p.seen), p.ko_turns, p.heading,
			canon(p.alerted), canon(p.target), p.chase_id, canon(p.awake)])
	var fs := []
	for f in state.furniture:
		fs.append("%d%s%s%s%d" % [f.id, "r" if f.revealed else "-", "f" if f.forced else "-", "e" if f.emptied else "-", f.discovered_by])
	return "etat tour=%d rang=%d alarme=%s ronde=%s fini=%s des=%d | %s | %s" % [state.table_round, state.turn_index,
		canon(state.alarm), canon(state.ronde_started), canon(state.over), state.dice.rng_state(), " ".join(parts), " ".join(fs)]


## Gestes possibles du voleur dont c'est le tour, triés par leur forme canonique.
func candidates(state: GameState) -> Array:
	var thief := state.current_thief()
	var result := []
	if thief.skips_turn:
		return result
	for c in TurnOptions.gate_cells(state, thief):
		result.append({"type": "gate", "cell": c})
	for c in TurnOptions.climb_cells(state, thief):
		result.append({"type": "climb", "cell": c})
	for c in TurnOptions.jump_cells(state, thief):
		result.append({"type": "jump", "cell": c})
	if TurnOptions.can_leave(state, thief):
		result.append({"type": "leave"})
	for l in TurnOptions.locks(state, thief):
		if thief.ap > 0:
			result.append({"type": "work", "target": l["target"], "points": mini(thief.ap, 3)})
		if int(l["worked"]) > 0:
			result.append({"type": "open", "target": l["target"]})
	for a in TurnOptions.attacks(state, thief):
		for m in a["modes"]:
			result.append({"type": "attack", "target": a["id"], "mode": m})
	var reach := TurnOptions.reachable(state, thief)
	for cell in reach:
		result.append({"type": "move", "path": reach[cell]["path"]})
	var keyed := []
	for c in result:
		keyed.append([canon(c), c])
	keyed.sort_custom(func(a, b): return a[0] < b[0])
	return keyed.map(func(k): return k[1])


func play(seed_value: int, mode: String) -> Array:
	var data := GameData.load_default()
	var config := GameSetup.solo_config(data) if mode == "solo" else GameSetup.hot_seat_config(data, ["apache", "chatte", "gros_bras", "serrurier"])
	var state := GameSetup.new_game(data, seed_value, config)
	var pilot := RandomNumberGenerator.new()
	pilot.seed = seed_value * 7 + 1
	var lines := ["partie graine=%d mode=%s" % [seed_value, mode]]
	var evs := TurnFlow.start_game(state)
	for e in evs:
		lines.append("  " + canon(e))
	lines.append(digest(state))
	var actions := 0
	var commands := 0
	while not state.over and commands < 1500:
		var options := candidates(state)
		var command: Dictionary
		if options.is_empty() or actions >= 5 or pilot.randi_range(0, 9) == 0:
			command = {"type": "end_turn"}
			actions = 0
		else:
			command = options[pilot.randi_range(0, options.size() - 1)]
			actions += 1
		lines.append("geste " + canon(command))
		for e in GameActions.apply(state, command):
			lines.append("  " + canon(e))
		lines.append(digest(state))
		commands += 1
	return lines


func _init() -> void:
	var args := {"sortie": "", "parties": "6"}
	for a in OS.get_cmdline_user_args():
		var kv := a.split("=")
		if kv.size() == 2:
			args[kv[0]] = kv[1]
	DirAccess.make_dir_recursive_absolute(args["sortie"])
	for i in int(args["parties"]):
		for mode in ["solo", "tour"]:
			var seed_value := 1000 + i * 37
			var lines := play(seed_value, mode)
			var f := FileAccess.open(args["sortie"].path_join("%s_%d.txt" % [mode, seed_value]), FileAccess.WRITE)
			f.store_string("\n".join(lines) + "\n")
			f.close()
			print("temoin ", mode, " ", seed_value, " : ", lines.size(), " lignes")
	quit(0)
