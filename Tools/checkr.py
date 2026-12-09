import sys, cardsim, multiprocessing as mp
src = open("levels2.py").read()
head = src.split('if len(sys.argv) > 1 and sys.argv[1] == "check":')[0]
g = {}; exec(compile(head, "levels2.py", "exec"), g)
def run(i):
    cardsim.orients = lambda card, flips: [(0, False)]
    cardsim.FIXED = True
    d = g["LV"][i]
    cards = [cardsim.Card(t, n, sh or "1", pc) for (t, n, sh, pc) in d["cards"]]
    r = cardsim.solve(d["rows"], cards, 400000)
    return r
if __name__ == "__main__":
    for i in [int(a) - 1 for a in sys.argv[1:]]:
        with mp.Pool(1) as p:
            res = p.apply_async(run, (i,))
            try: r = res.get(timeout=150)
            except mp.TimeoutError: r = "WALLTIME"
        print(i + 1, g["LV"][i]["title"], "->", r if not isinstance(r, list) else "ok %d" % len(r), flush=True)
