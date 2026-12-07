"""Python twin of Board.cs + BoardCards.cs (card tools) for designing / verifying levels quickly."""
import itertools

DELTA = [(0, 1), (1, 0), (0, -1), (-1, 0)]
NAMED = {"1": "#", "2": "##", "3": "###", "4": "####", "5": "#####", "d": "#.|.#", "d3": "#..|.#.|..#", "sq": "##|##",
         "x": ".#.|###|.#.", "3x3": "###|###|###", "L": "#.|##", "T": "###|.#.", "2x3": "##|##|##", "2x4": "##|##|##|##",
         "o": "#.#|...|#.#", "dd": "#.|.#|#.", "xd": "#.#|.#.|#.#"}

def opp(d): return (d + 2) % 4
def rotmask(m): return sum(1 << ((i + 1) % 4) for i in range(4) if m & (1 << i))

class C:
    __slots__ = ("h", "mask", "ramp", "start", "goal", "locked", "house", "rock")
    def __init__(s, h=1, mask=0, ramp=None, start=None, goal=None, locked=False, house=0, rock=False):
        s.h, s.mask, s.ramp, s.start, s.goal, s.locked, s.house, s.rock = h, mask, ramp, start, goal, locked, house, rock
    def copy(s): return C(s.h, s.mask, s.ramp, s.start, s.goal, s.locked, s.house, s.rock)
    @property
    def empty(s): return s.h < 0
    @property
    def water(s): return s.h <= 0
    @property
    def lake(s): return s.h == 0
    def m(s): return ((1 << s.ramp) | (1 << opp(s.ramp))) if s.ramp is not None else s.mask
    def road(s): return not s.water and (s.ramp is not None or s.mask != 0)
    def edge(s, d): return s.h + 1 if s.ramp is not None and d == s.ramp else s.h
    def key(s): return (s.h, s.mask, s.ramp, s.rock)

def parse_cell(t):
    if t in ("_", "."): return C(h=-1)
    c = C(h=int(t[0]))
    ch = t[1] if len(t) > 1 else '-'
    if ch in 'NESW': c.ramp = 'NESW'.index(ch)
    elif ch != '-': c.mask = int(ch, 16)
    last = ''
    for f in t[2:]:
        if f.isdigit():
            if last == 'A': c.start = int(f)
            elif last == 'B': c.goal = int(f)
            elif last == 'H': c.house = int(f) + 1
            continue
        last = f
        if f == 'A': c.start = 0; c.locked = True
        elif f == 'B': c.goal = 0; c.locked = True
        elif f == 'L': c.locked = True
        elif f == 'H': c.house = 1; c.locked = True
        elif f == 'O': c.rock = True
    return c

class Board:
    def __init__(s, rows):
        s.H = len(rows); s.W = len(rows[0].split())
        s.g = {}
        for r, row in enumerate(rows):
            toks = row.split()
            assert len(toks) == s.W, (r, row, len(toks), s.W)
            for x, t in enumerate(toks): s.g[(x, s.H - 1 - r)] = parse_cell(t)
    def clone(s):
        b = Board.__new__(Board); b.W, b.H = s.W, s.H; b.g = {p: c.copy() for p, c in s.g.items()}; return b
    def inb(s, p): return p in s.g
    def key(s): return tuple(s.g[(x, y)].key() for y in range(s.H) for x in range(s.W))
    def connects(s, a, d):
        b = (a[0] + DELTA[d][0], a[1] + DELTA[d][1])
        if b not in s.g: return False
        ca, cb = s.g[a], s.g[b]
        if not ca.road() or not cb.road(): return False
        if not (ca.m() & (1 << d)) or not (cb.m() & (1 << opp(d))): return False
        return ca.edge(d) == cb.edge(opp(d))
    def reach(s, st):
        seen = {st}; stack = [st]
        while stack:
            c = stack.pop()
            for d in range(4):
                if s.connects(c, d):
                    n = (c[0] + DELTA[d][0], c[1] + DELTA[d][1])
                    if n not in seen: seen.add(n); stack.append(n)
        return seen
    def solved(s):
        st = {c.start: p for p, c in s.g.items() if c.start is not None}
        gl = {c.goal: p for p, c in s.g.items() if c.goal is not None}
        return all(gl.get(v) in s.reach(p) for v, p in st.items())
    def buildable(s, p):
        c = s.g.get(p)
        return c is not None and not c.locked and not c.lake and not c.road() and c.house == 0 and not c.rock

def parse_shape(code):
    rows = NAMED.get(code, code).split('|')
    cells = [(x, len(rows) - 1 - r) for r in range(len(rows)) for x, ch in enumerate(rows[r]) if ch == '#']
    return center(cells)

def parse_piece(code):
    rows = code.split('|'); pos = []; cl = []
    for r, line in enumerate(rows):
        for x, t in enumerate(line.split()):
            if t == '.': continue
            pos.append((x, len(rows) - 1 - r)); cl.append(parse_cell(t))
    return center(pos), cl

def center(cells):
    cx = sum(p[0] for p in cells) / len(cells); cy = sum(p[1] for p in cells) / len(cells)
    best = None; bd = 1e9
    for p in cells:
        d = (p[0] - cx) ** 2 + (p[1] - cy) ** 2
        if d < bd - 1e-4: bd = d; best = p
    return [(p[0] - best[0], p[1] - best[1]) for p in cells]

def turn(o, rot, flip):
    x, y = o
    if flip: x = -x
    for _ in range(rot % 4): x, y = y, -x
    return (x, y)

def turn_cell(c, rot, flip):
    c = c.copy()
    if flip:
        m = c.mask; c.mask = (m & 5) | ((m & 2) << 2) | ((m & 8) >> 2)
        if c.ramp in (1, 3): c.ramp = opp(c.ramp)
    for _ in range(rot % 4):
        c.mask = rotmask(c.mask)
        if c.ramp is not None: c.ramp = (c.ramp + 1) % 4
    return c

class Card:
    def __init__(s, tool, n=1, shape="1", piece=None):
        s.tool, s.n = tool, n
        if tool == "Insert": s.shape, s.piece = parse_piece(piece)
        else: s.shape, s.piece = parse_shape(shape), None
    def place(s, a, rot, flip): return [(a[0] + turn(o, rot, flip)[0], a[1] + turn(o, rot, flip)[1]) for o in s.shape]

EMPTY = lambda: C(h=-1)
FIXED = False   # True: cards are used as printed (no turning or flipping; a copy is not turned)

def use(b, card, a, bb, rot, flip, tt):
    """returns new board or None"""
    t = card.tool
    cells = card.place(a, rot, flip)
    if t == "Insert":
        if not all(b.buildable(p) for p in cells): return None
        n = b.clone()
        for p, pc in zip(cells, card.piece): c = turn_cell(pc, rot, flip); c.locked = False; n.g[p] = c
        return n
    if t == "Destroy":
        hit = [p for p in cells if p in b.g and not b.g[p].locked and not b.g[p].empty]
        if not hit: return None
        n = b.clone()
        for p in hit: n.g[p] = EMPTY()
        return n
    if t in ("Copy", "Push"):
        if not all(p in b.g for p in cells): return None
        if any(b.g[p].start is not None or b.g[p].goal is not None for p in cells): return None
        if t == "Push" and any(b.g[p].locked or b.g[p].lake for p in cells): return None
        if all(b.g[p].empty for p in cells): return None
        tiles = [b.g[p] for p in cells]
        w = b.clone()
        if t == "Push":
            for p in cells: w.g[p] = EMPTY()
        to = []
        for p, tile in zip(cells, tiles):
            if tile.empty: to.append(None); continue
            o = turn((p[0] - a[0], p[1] - a[1]), tt, False); q = (bb[0] + o[0], bb[1] + o[1])
            if not w.buildable(q): return None
            to.append(q)
        for q, tile in zip(to, tiles):
            if q is None: continue
            c = turn_cell(tile, tt, False); c.locked = False; c.start = c.goal = None; w.g[q] = c
        return w
    if t == "Rotate":
        if not all(p in b.g and not b.g[p].locked for p in cells): return None
        xs = [p[0] for p in cells]; ys = [p[1] for p in cells]
        c2 = (min(xs) + max(xs), min(ys) + max(ys)); S = set(cells); mp = []
        for p in cells:
            d = (p[0] * 2 - c2[0], p[1] * 2 - c2[1]); r = (d[1], -d[0])
            if (r[0] + c2[0]) % 2 or (r[1] + c2[1]) % 2: mp = None; break
            q = ((r[0] + c2[0]) // 2, (r[1] + c2[1]) // 2)
            if q not in S: mp = None; break
            mp.append((p, q))
        if mp is None: mp = [(p, p) for p in cells]   # the pattern doesn't map onto itself: each tile turns in place
        if not any(b.g[p].road() or (len(cells) > 1 and not b.g[p].empty) for p in cells): return None
        n = b.clone()
        for p, q in mp: n.g[q] = turn_cell(b.g[p], 1, False)
        return n
    if t == "Swap":
        A = cells; B = card.place(bb, rot, flip)
        if set(A) & set(B): return None
        if not all(p in b.g and not b.g[p].locked for p in A + B): return None
        if all(b.g[p].empty for p in A) and all(b.g[p].empty for p in B): return None
        n = b.clone()
        for p, q in zip(A, B): n.g[p], n.g[q] = b.g[q].copy(), b.g[p].copy()
        return n
    if t == "Slide":
        d = tt % 4; step = DELTA[d]
        starts = sorted(cells, key=lambda p: -(p[0] * step[0] + p[1] * step[1]))
        w = b.clone(); anyl = False
        for s0 in starts:
            if s0 not in w.g: return None
            if w.g[s0].empty: continue
            if w.g[s0].locked: return None
            chain = [s0]; cur = s0
            while True:
                nx = (cur[0] + step[0], cur[1] + step[1])
                if nx not in w.g or w.g[nx].empty: break
                if w.g[nx].locked: return None
                chain.append(nx); cur = nx
            for p in reversed(chain):
                to = (p[0] + step[0], p[1] + step[1])
                if to in w.g: w.g[to] = w.g[p].copy()
            w.g[s0] = EMPTY(); anyl = True
        return w if anyl else None
    if t in ("Raise", "Lower"):
        dd = 1 if t == "Raise" else -1; hit = []
        for p in cells:
            if p not in b.g or b.g[p].water: continue
            c = b.g[p]; h = c.h + dd
            if c.locked or h < 1 or h > 3: return None
            hit.append(p)
        if not hit: return None
        n = b.clone()
        for p in hit: n.g[p].h += dd
        return n
    return None

def orients(card, flips):
    seen = set(); out = []
    for f in ([False, True] if flips else [False]):
        for r in range(4):
            sh = [turn(o, r, f) for o in card.shape]
            pcs = [turn_cell(c, r, f).key() for c in card.piece] if card.piece else [None] * len(sh)
            k = tuple(sorted(zip(sh, pcs)))
            if k not in seen: seen.add(k); out.append((r, f))
    return out

def corridor(b):
    """cells near the routes from starts and goals"""
    rs = set()
    for p, c in b.g.items():
        if c.start is not None or c.goal is not None: rs |= b.reach(p)
    near = set(rs)
    for p in rs:
        for d in DELTA:
            for k in (1, 2):
                q = (p[0] + d[0] * k, p[1] + d[1] * k)
                if q in b.g: near.add(q)
    return near

def moves(b, cards, uses):
    cells = list(b.g)
    near = corridor(b)
    for ci, card in enumerate(cards):
        if uses[ci] <= 0: continue
        t = card.tool
        carry = t in ("Copy", "Push")
        if t == "Slide":
            for a in cells:
                if b.g[a].empty or b.g[a].locked: continue
                for d in range(4):
                    n = use(b, card, a, a, d, False, d)
                    if n: yield (ci, t, a, None, d, False, d), n
            continue
        for rot, flip in orients(card, t == "Insert" or carry):
            for a in cells:
                pl = card.place(a, rot, flip)
                if t not in ("Copy", "Push", "Swap"):
                    if not any(p in near for p in pl): continue
                    n = use(b, card, a, a, rot, flip, 0)
                    if n: yield (ci, t, a, None, rot, flip, 0), n
                    continue
                if not any(p in b.g and b.g[p].road() for p in pl) and t != "Swap": continue
                for q in cells:
                    if q == a: continue
                    for tt in (range(4) if carry and not FIXED else [0]):
                        tgt = [(q[0] + turn(turn(o, rot, flip), tt, False)[0], q[1] + turn(turn(o, rot, flip), tt, False)[1]) for o in card.shape]
                        if not any(p in near for p in tgt) and not any(p in near for p in pl): continue
                        n = use(b, card, a, q, rot, flip, tt)
                        if n: yield (ci, t, a, q, rot, flip, tt), n

def solve(rows, cards, limit_states=400000):
    b = Board(rows)
    if b.solved(): return "ALREADY"
    uses0 = tuple(c.n for c in cards)
    total = sum(uses0)
    count = [0]
    def dfs(b, uses, depth, seen, path):
        if b.solved(): return list(path)
        if depth == 0: return None
        k = (b.key(), uses)
        if k in seen: return None
        seen.add(k); count[0] += 1
        if count[0] > limit_states: raise TimeoutError
        for mv, n in moves(b, cards, uses):
            u = list(uses); u[mv[0]] -= 1
            path.append(mv)
            r = dfs(n, tuple(u), depth - 1, seen, path)
            if r is not None: return r
            path.pop()
        return None
    for depth in range(1, total + 1):
        try:
            r = dfs(b, uses0, depth, set(), [])
        except TimeoutError:
            return "TIMEOUT"
        if r is not None: return r
    return None
