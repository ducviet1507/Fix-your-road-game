import sys, cardsim
src = open("levels2.py").read()
head = src.split('if len(sys.argv) > 1 and sys.argv[1] == "check":')[0]
g = {}; exec(compile(head, "levels2.py", "exec"), g)
cardsim.orients = lambda card, flips: [(0, False)]
cardsim.FIXED = True
for i, d in enumerate(g["LV"][:10]):
    cards = [cardsim.Card(t, n, sh or "1", pc) for (t, n, sh, pc) in d["cards"]]
    r = cardsim.solve(d["rows"], cards, 300000)
    print(i + 1, d["title"], "->", r if not isinstance(r, list) else "ok %d moves" % len(r), flush=True)
