# Fix Your Road: levels 1-50 after the original game (walkthrough 9WQcTWxkuhE), with the original's cards
# (Insert pieces, Bomb / Copy / Hand / Rotate / Swap / Push patterns, Raise / Lower), maps turned for portrait.
# Writes ClassicLevels.cs; `python levels2.py check [n...]` verifies with cardsim.py.
import sys
from cardsim import Card, solve

LV = []
def lv(title, theme, vehicle, cards, rows, new=None, note=None):
    LV.append(dict(title=title, theme=theme, vehicle=vehicle, cards=cards, rows=rows, new=new or [], note=note))

def R(piece, n=1): return ("Insert", n, None, piece)
def B(shape="1", n=1): return ("Destroy", n, shape, None)
def CP(shape="1", n=1): return ("Copy", n, shape, None)
def HD(shape="1", n=1): return ("Push", n, shape, None)
def RO(shape="1", n=1): return ("Rotate", n, shape, None)
def SW(shape="1", n=1): return ("Swap", n, shape, None)
def PU(shape="1", n=1): return ("Slide", n, shape, None)
def UP(shape="1", n=1): return ("Raise", n, shape, None)
def DN(shape="1", n=1): return ("Lower", n, shape, None)

# 1-10 ------------------------------------------------------------------------------------------------
lv("First Gap", "Meadow", "sedan", [R("15"), R("1c")], [
    "1- 1- 1- 1- 1- 1-",
    "1- 14B 1- 1- 1- 1-",
    "1- 15 1- 1- 1- 1-",
    "1- _ _ 1a 1a 18A",
    "1- 1- _ 1- 1- 1-",
    "0- 0- 1- 1- 1- 1-",
    "0- 0- 0- 1- 1- 1-",
], new=["Insert"], note="Drag the road piece onto the gap. Tap the card again to turn it.")
lv("Around The Lake", "Crimson", "taxi", [R("15"), R("15"), R("15"), R("15")], [
    "14B 1- 1- 1- 1- 14A",
    "15 0- 0- 0- 0- 15",
    "1- 0- 0- 0- 0- 1-",
    "15 0- 0- 0- 0- 15",
    "15 0- 0- 0- 0- 1-",
    "15 0- 0- 0- 0- 15",
    "13 1a 1- 1a 1a 19",
    "1- 1- 1- 1- 1- 1-",
])
lv("Night Climb", "Night", "police", [R("1N"), R("1N"), R("25"), R("13"), R("1a")], [
    "0- 0- 1- 1- 1- 14B",
    "0- 1- 1- 1- 1- 15",
    "1- 1- 26 2a _ 19",
    "1- 1- _ 2- 1- 1-",
    "1- 1- 25 2- 1- 1-",
    "1- 1- _ 1- 1- 0-",
    "1- 1- 15 1- 1- 0-",
    "12A _ _ 1- 1- 1-",
])
lv("Farm Track", "Autumn", "animal", [R("2a 2a"), R("2a 2a"), R("2a 2a"), R("2a 2c")], [
    "2- 2- 2- 2- 2- 2-",
    "22A 2a _ _ 2a 2c",
    "2- 1- 1- 1- 2- 25",
    "2- 1- 1- 1- 2- _",
    "2- 1- 1- 1- 2- _",
    "2- 1- 1- 1- 2- 25",
    "2- 2- 22B _ _ 29",
    "2- 2- 2- 2- 2- 2-",
])
lv("Rock In The Way", "Blossom", "animal", [B("2"), R("15|15")], [
    "1- 1- 1- 1- 1- 1-",
    "12B 1a 1a 1c 1- 1-",
    "1- 1- 1- 15 1- 1-",
    "0- 0- 1- 2-O 1- 1-",
    "0- 0- 1- 2-O 1- 1-",
    "0- 0- 1- 13 1a 18A",
    "0- 0- 1- 1- 1- 1-",
    "0- 0- 1- 1- 1- 1-",
], new=["Destroy"], note="Rocks block the way: bomb them, then lay road in the holes.")
lv("Uptown", "Autumn", "sedan", [B("3x3"), R("1N"), R("25"), R("25")], [
    "2-H 2-H1 2-H 2-H1 2-H 2- 2-",
    "2-H 2- 24B 2-H1 2- 2- 2-",
    "2- 2-O 2-O 2-O 2-H 2- 2-",
    "2- 2-O 2-O 2-O 2- 2- 2-",
    "1- 1-O 1-O 1-O 1- 1- 1-",
    "1- 1- 15 1- 1- 1- 1-",
    "1- 1- 13 1a 1a 1c 1-",
    "1- 1- 1- 1- 1- 11A 1-",
])
lv("Dune Trail", "Desert", "animal", [B("1"), R("1a 1a")], [
    "1- 1- 1- 1- 1- 14B 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "12A 1a 1a 1-O _ 19 1-",
    "0- 0- 1- 1- 1- 1- 1-",
    "0- 0- 0- 1- 1- 1- 1-",
    "0- 0- 0- 1- 1- 1- 1-",
    "0- 0- 1- 1- 1- 1- 1-",
])
lv("City Canal", "Tropical", "boat", [B("2"), R("1a 1a"), R("15")], [
    "1-H1 1-H1 1-H1 1- 1- 14B 1-H1",
    "1- 16 1a 1a 1a 19 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 13 1a 1-O 1-O 1c 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 16 1a _ 1a 19 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "12A 19 1- 1- 1- 1- 1-",
], note="Boats sail the canals: the same rules as roads.")
lv("Red Zigzag", "Crimson", "van", [B("x"), R("1c"), R("15")], [
    "0- 1- 1- 1- 1- 1- 1-",
    "0- 12A 1a 1c 1- 1- 1-",
    "0- 1- 1- 13 1a _ 1-",
    "0- 1- 1- 1- 1-O 15 1-",
    "0- 1- 1- 1-O 1-O 1-O 1-",
    "0- 1- 1- 1- 1-O 15 1-",
    "0- 1- 1- 1- 12B 19 1-",
    "0- 1- 1- 1- 1- 1- 1-",
])
lv("Snow Line", "Winter", "train", [B("1"), R("13"), R("13"), R("13")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "1- _ 1a 1a 1a _ 1-",
    "1- 15 _ _ _ 15 1-",
    "12A 19 _ _ _ 15 1-",
    "1- 1- 1- 1- 12B 1-O 1-",
    "1- 1- 1- 1- 1- 1- 1-",
], note="Trains run on rails: lay the missing track.")
# 11-20 -----------------------------------------------------------------------------------------------
lv("Deer Walk", "Meadow", "animal", [R("1a 1a")], [
    "0- 1- 1- 1- 1- 1-",
    "0- 12A 1a _ _ 18B",
    "0- 0- 1- 1- 1- 1-",
    "0- 0- 1- 1- 1- 1-",
    "0- 0- 0- 1- 1- 1-",
])
lv("Copy The Bridge", "Meadow", "sedan", [CP("1")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "12A 1a 1c 1- 1- 1- 1-",
    "1-H 1- 15 1- 1- 1- 1-",
    "0- 0- 13 1a _ 1a 1c",
    "0- 0- 0- 1- 0- 1- 15",
    "0- 0- 0- 1- 0- 1- 11B",
    "0- 0- 0- 0- 0- 1- 1-",
], new=["Copy"], note="Copy: tap a piece, then tap where the copy goes.")
lv("River Crossing", "Desert", "animal", [B("2"), R("1a"), R("15")], [
    "1- 1- 1- 0- 1- 1- 1-",
    "12A 1a 1a _ 1a 1c 1-",
    "1- 1- 1- 0- 1- 15 1-",
    "1- 1- 1- 0- 1-O 1-O 1-",
    "1- 1- 1- 0- 0- 15 1-",
    "1- 1- 1- 1- 0- 11B 1-",
    "1- 1- 1- 1- 0- 0- 1-",
])
lv("Desert Express", "Desert", "train", [B("2"), B("1"), B("1"), R("1a 1a|1- 1-")], [
    "1-H1 1-H1 1- 1- 1- 1- 1-",
    "1-H1 14B 1- 1- 1- 1- 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 13 1a 1-O 1-O 1a 1c",
    "1- 1- 1- 1-O 1-O 1- 15",
    "1- 1- 1- 1- 1- 1- 15",
    "0- 0- 1- 1- 1- 1- 15",
    "0- 0- 0- 1- 1- 1- 11A",
])
lv("Ring Road", "Crimson", "sedan", [CP("1"), CP("2")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 12A 1a _ 1a 1c 1-",
    "1- 1- 0- 0- 0- 15 1-",
    "1- 1- 0- 0- 0- 15 1-",
    "1- 1- 0- 0- 0- _ 1-",
    "1- 1- 1- 1- 1- _ 1-",
    "1- 1- 1- 1- 1- 11B 1-",
])
lv("Up To The House", "Blossom", "van", [B("1"), CP("2")], [
    "0- 1- 1-H 14B 1- 1- 0-",
    "0- 1- 1- 15 1- 1- 0-",
    "1- 1- 1- 13 1a 1a 1c",
    "1- 1- 1- 1- 1- 1- 15",
    "0- 1- 1- 1- 1- 1- 15",
    "0- 1- 1- 1- 1- 1- 15",
    "0- 16 1a 1a 1-O _ 19",
    "0- 15 1- 1- 1- 1- 0-",
    "0- 11A 1- 1- 1- 1- 0-",
])
lv("Village Canal", "Blossom", "boat", [B("sq"), CP("1", 3)], [
    "1-H 1-H 14B 1- 1- 1-H 1-",
    "1-H 1- 15 1- 1- 1- 1-",
    "1- 1- 13 1a 1a 1c 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1-O 1-O 15 1-",
    "1- 16 1a 1-O 1-O 19 1-",
    "1- _ 1- 1- 1- 1- 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 11A 1- 1- 1- 1- 1-",
])
lv("Frozen Trail", "Winter", "animal", [B("1"), R("15"), B("3"), R("15|15|15")], [
    "1- 1- 1- 1- 1- 14B 1-",
    "1- 1- 1- 1- 1- 1-O 1-",
    "1-H 1- 1- 1- 1- 1-O 1-",
    "1- 1- 1- 1- 1- 1-O 1-",
    "1- 1- 16 1a 1a 19 1-",
    "0- 1- 1-O 1- 1- 1- 1-",
    "0- 1- 15 1- 1- 1- 1-",
    "0- 1- 15 1- 1- 1- 1-",
    "0- 0- 11A 1- 1- 1- 1-",
])
lv("Ice Lake Line", "Winter", "train", [B("1"), R("15"), CP("sq")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "12A 1a 1a 1a 1a 1c 1-",
    "1- 1- 1- 0- 0- 15 1-",
    "1- 0- 0- 0- 0- 1-O 1-",
    "1- 0- 0- 0- 0- 15 1-",
    "1- _ _ 1a 1a 19 1-",
    "1- _ _ 1- 1- 1- 1-",
    "1- 11B 1- 1- 1- 1- 1-",
])
lv("Camp Road", "Meadow", "taxi", [B("3"), R("15"), R("15")], [
    "0- 0- 1- 1- 1- 1- 1-",
    "0- 0- 1-H 1-H 1- 1- 1-",
    "0- 0- 12A 1a 1a 1a 1c",
    "0- 0- 1- 1- 1- 1- 15",
    "0- 1- 1- 1-O 1-O 1-O 1-O",
    "0- 1- 1- 1- 1- 1- 1-O",
    "0- 1- 1- 1- 1- 1- 11B",
])
# 21-30 -----------------------------------------------------------------------------------------------
lv("Fire Call", "Night", "ambulance", [B("1"), R("1a"), R("13"), R("13")], [
    "1- 1- 1- 1-H1 1- 1- 1-",
    "1- _ 1a 1a 1-O 1a 18B",
    "1- 15 0- 0- 0- 1- 1-",
    "1- 15 0- 0- 0- 1- 1-",
    "1- 15 0- 16 1a 1c 1-",
    "1- 15 1- 15 1- 15 1-",
    "12A _ 1- 13 1a 19 1-",
    "1- 1- 1- 1- 1- 1- 1-",
])
lv("Long Way Round", "Tropical", "sedan", [B("1"), R("1a 1a"), R("1a 1a"), R("1a 1a")], [
    "16 1a 1a _ _ 1a 1c",
    "15 1- 1- 1- 1- 1- 15",
    "15 12 0- 1- 1- 18 15",
    "_ 0- 0- 1- 1- 1- 15",
    "_ 0- 0- 1- 1- 1- 15",
    "15 1- 1- 1- 1- 1- 1-O",
    "15 1- 0- 0- 1- 1- _",
    "15 12 0- 0- 1- 18 15",
    "11A 1- 1- 1- 1- 1- 11B",
])
lv("Hand Over", "Tropical", "animal", [HD("1")], [
    "1- 1- 1- 1- 1- 1-",
    "12A 1a 1a 1c 1- 1-",
    "1- 1- 1- 15 1- 1-",
    "0- 0- 0- _ 1- 1-",
    "0- 0- 0- 13 1a 18B",
    "0- 0- 0- 1- 1- 15",
    "0- 0- 0- 1- 1- 1-",
], new=["Push"], note="The hand picks tiles up and puts them down somewhere else.")
lv("Oasis Town", "Desert", "van", [HD("sq"), HD("1")], [
    "1- 1-H1 1-H1 1-H1 1- 1- 1-",
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 16 1a _ _ 1c 1-",
    "1- 15 1- _ _ 15 1-",
    "1- 15 1- 1- 1- 15 1-",
    "1- _ 1- 1- 1- 13 18A",
    "1- 15 1- 1a 1a 1- 1-",
    "1- 11B 1- 1- 1- 1- 15",
])
lv("Rush Hour", "Autumn", "sedan", [HD("1"), B("1"), R("1E"), R("1a"), R("13"), HD("1")], [
    "1-H1 1-H1 1- 1-H 1- 1-H1 1-H1",
    "1- 1- 1- 2- 2- 1- 1-",
    "12A2 1a _ _ 2a 1W 18B2",
    "1- 1- 1- 2- 2- 1- 1-",
    "12A1 1a 1a 1-O _ 1a 18B1",
    "1- 1- 1- 1- 1- 1- 1-",
    "1- _ 1a 1a 1a 1a 18B",
    "0- 11A 1- 1a 1a 1- 0-",
], note="Three cars this time: every car needs its own road.")
lv("Twist And Turn", "Crimson", "taxi", [RO("1", 4)], [
    "1- 1- 1- 1- 1- 1- 1-",
    "12A 1a 1a 16 1- 1- 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "1- 13 1a 1c 1- 1- 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 19 1a 1a 1a 1c 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "0- 0- 1- 1- 1- 11B 1-",
], new=["Rotate"])
lv("Race Track", "Autumn", "police", [B("1"), R("15"), CP("sq")], [
    "1- 16 1a 1a 1a 1c 1-",
    "1- 15 1- 1- 1- 15 1-",
    "1- 15 1- 0- 0- 15 1-",
    "1- 15 1- 0- 0- 1-O 1-",
    "1- 15 1- 0- 0- 15 1-",
    "1- 15 1- 1- 1- 15 1-",
    "1- 11A 1- 1- 1- 15 1-",
    "1- 12B _ _ 1a 19 1-",
    "1- 1- _ _ 1- 1- 1-",
])
lv("Meadow Canal", "Meadow", "boat", [B("1"), RO("2"), CP("1", 2)], [
    "1- 1- 1- 1- 1- 14B 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 13 19 1-",
    "1- 1- 1- 1- 1a 1- 1-",
    "1- 16 1a _ 19 1- 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 1-O 1- 1- 1- 1- 1-",
    "1- 15 1- 1- 1- 1- 1-",
    "1- 11A 1- 1- 1- 1- 1-",
])
lv("Sand U-Turn", "Desert", "sedan", [B("1"), CP("1"), RO("2")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 16 1a 1a 1a 16 1-",
    "1- 15 1- 1- 1- 1a 1-",
    "1- 15 1- 1- 1- 15 1-",
    "1- 15 1- 1- 1- 1-O 1-",
    "1- 11A 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 11B 1-",
    "1- 1- 1- 1- 1- 1- 1-",
])
lv("Swap Shop", "Winter", "van", [SW("1")], [
    "1- 1- 14B 1- 1- 1- 1-",
    "1- 1- 15 1- 1- 1- 1-",
    "0- 1- 13 1a 1c 1- 1-",
    "0- 0- 1- 1- _ 1- 1-",
    "0- 0- 1- 1- 15 1- 1-",
    "0- 1- 1- 1- 15 1- 1-",
    "1- 1- 1- 1- 11A 1- 15",
    "1- 1- 1- 1- 1- 1- 1-",
], new=["Swap"])
# 31-40 -----------------------------------------------------------------------------------------------
lv("Harvest Line", "Autumn", "train", [RO("2"), RO("1")], [
    "1- 1- 1- 2- 2- 2- 2-",
    "1- 14B 1- 2- 2- 2- 2-",
    "1- 15 1- 1- 2- 2- 2-",
    "1- 13 1a 16 1- 1- 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "1- 13 1a 19 1- 1- 1-",
    "1- 1a 1- 1- 1- 1- 1-",
    "1- 13 1a 1a 1a 1a 18A",
])
lv("Junction", "Desert", "train", [SW("2")], [
    "0- 1- 1- 1- 1- 1- 1-",
    "0- 1- 16 1a 1a 18B 1-",
    "0- 1- 1- 1- 1- 1- 1-",
    "0- 1- 1- 1- 1- 1- 1-",
    "1- 1- 15 1- 1- 1- 1-",
    "12A 1a 19 1- 15 1- 1-",
    "1- 1- 1- 1- 15 1- 1-",
    "1- 1- 1- 1- 1- 1- 1-",
])
lv("Big Hand", "Desert", "taxi", [B("1"), HD("3x3")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 1- 1- 1- 1- 14B 1-",
    "1- 1- 1- 1-O _ _ 1-",
    "12A 1a 1a _ _ _ 1-",
    "0- 1- 1- _ _ _ 1-",
    "0- 0- 1- 1- 1- 1- 1-",
    "0- 0- 1- 1- 1- 15 1-",
    "0- 0- 1- 1a 1a 19 1-",
    "0- 0- 1- 1- 1- 1- 1-",
])
lv("Loop Lines", "Autumn", "train", [SW("2")], [
    "1- 1- 1- 1-H1 1- 1- 1-",
    "1- 14B 1- 15 1- 16 1c",
    "1- 15 1- 15 1- 13 19",
    "1- 1a 1- 1- 1- 1- 1-",
    "1- 1a 1- 1- 1- 1- 1-",
    "1- 13 1a 1a 1a 1c 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 11A 1-",
])
lv("Over The River", "Night", "police", [B("1"), RO("2"), R("1E"), R("2a")], [
    "1- 1- 1- 0- 1- 1- 1-",
    "12A 1a 1-O _ 1W 1a 16",
    "1- 1- 1- 0- 1- 1- 1a",
    "1- 1- 1- 0- 1- 1- 15",
    "1- 1- 1- 0- 1- 1- 11B",
    "1- 1- 1- 0- 1- 1- 1-",
    "1- 1- 1- 0- 1- 1- 1-",
    "1- 1- 1- 0- 0- 1- 1-",
])
lv("Fern Path", "Tropical", "animal", [RO("sq")], [
    "0- 0- 1- 1- 1- 1-",
    "1- 1- 1- 1- 1- 1-",
    "12A 1a 16 1a 1- 1-",
    "1- 1- 15 1- 1- 1-",
    "1- 1- 1- 15 1- 1-",
    "1- 1- 1- 11B 1- 0-",
])
lv("Moonlit Loop", "Night", "van", [HD("1", 2), B("1"), CP("2")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 16 1a _ _ 1c 1-",
    "1- 15 1- 1- 1- 15 1-",
    "1- 15 1- 0- 1- 1-O 0-",
    "15 15 0- 0- 1- 15 0-",
    "1- _ 1- 1- 1- 15 0-",
    "15 15 1- 1- 1- 15 0-",
    "1- 11B 1- 1a 1a 11A 1-",
])
lv("Station Swap", "Winter", "van", [SW("1"), SW("4")], [
    "1-H1 1-H1 1- 1- 1-H1 1-H1 1-",
    "1- 1- 16 1a 1a 18B 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "12A 15 19 1- 1- 1- 1-",
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 1- 1- 1- 1- 1- 1a",
])
lv("Blossom Ice", "Blossom", "sedan", [B("1"), CP("1"), B("2"), CP("2")], [
    "1- 1- 0- 0- 0- 1- 1-",
    "1- 1- 0- 0- 0- 16 18B",
    "1- 1- 1- 0- 0- 1-O 1-",
    "1- 1- 1- 16 1a 19 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "12A 1-O 1-O 19 1- 1- 1-",
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 1- 1- 1- 1a 1a 1-",
])
lv("Green Waterway", "Tropical", "boat", [SW("2")], [
    "1- 1- 1- 1- 1- 1- 1-",
    "12A 1a 1c 1- 1- 1- 1-",
    "1- 1- 1- 1- 1- 1- 1-",
    "1- 1- 1- 1a 1c 1- 1-",
    "1- 1- 1- 1- 15 1- 1-",
    "1- 1- 1- 1- 13 1a 18B",
    "1- 1- 15 1- 1- 1- 1-",
    "1- 1- 13 1- 1- 1- 1-",
])
# 41-50 -----------------------------------------------------------------------------------------------
lv("Lantern Bay", "Night", "taxi", [SW("2"), RO("sq")], [
    "0- 1- 1- 1- 1- 1- 1-",
    "0- 14B 1- 1- 1- 1- 1-",
    "0- 15 1- 1- 1-H 15 1-",
    "0- 1- 15 1- 1- 13 1-",
    "0- 1a 19 1c 1- 1- 1-",
    "0- 1- 1- 1- 1- 1- 1-",
    "0- 1- 1- 1- 1a 18A 1-",
    "0- 0- 0- 0- 0- 0- 0-",
])
lv("Two Cars", "Meadow", "sedan", [PU("1"), R("1a")], [
    "1- 1- 1- 1- 14B1 1- 1-",
    "1- 1- 1- 1- 15 1- 1-",
    "1- 1- 1- 1- 15 1- 0-",
    "1- 1- 1- 15 1- _ 0-",
    "1- 1- 1- 1- 15 1- 1-",
    "12A 1a _ 18B 15 1- 1-",
    "1-H1 1- 1- 1- 15 1- 1-",
    "1-H1 1- 1- 1- 11A1 1- 1-",
], new=["Slide"], note="Push slides a row of tiles one step, up to the first hole.")
lv("Riverside", "Meadow", "van", [SW("1"), SW("1")], [
    "1- 1- 1- 1- 1- 0- 1-",
    "1- 1- 1- 1- 1- 0- 1-",
    "12A 1a 15 1a 1c 0- 1-",
    "1- 1- 1- 1- 1a 0- 1-",
    "1- 1- 1- 1- 11B 0- 1-",
    "1- 1- 1- 14B1 1- 0- 1-",
    "1- 1- 1- 13 1a 1- 18A1",
    "1a 1- 1- 1- 1- 1- 1-",
])
lv("Pink Steps", "Blossom", "animal", [PU("1"), UP("1"), PU("1")], [
    "2- 2- 2- 2- 2- 2- 2-",
    "2- 2- 2- 2a 2- 2a 2-",
    "22A 1a 2a 2- 2a 2- 28B",
    "0- 0- 0- _ 0- _ 0-",
    "0- 0- 0- 0- 0- 0- 0-",
    "2- 2- 2- 2- 2- 2- 2-",
], new=["Raise"])
lv("Maze", "Crimson", "sedan", [PU("1", 3)], [
    "1- 1- 1- 14B 1- 1- 1-",
    "16 1a 1c 15 16 1a 1c",
    "15 1- 15 1- 15 1- _",
    "13 1a 19 15 13 1a 19",
    "1- 1- 15 1- 1- 1- _",
    "16 1c 1- 15 1- 16 1c",
    "15 1- 15 1- 1- 15 _",
    "13 19 1- 15 1- 13 19",
    "1- 1- 1- 11A 1- 1- 1-",
])
lv("Castle Ring", "Crimson", "police", [B("1"), RO("sq"), R("13"), R("13"), R("23")], [
    "1- 1- 1- 1-H1 1- 1- 1-",
    "_ 1a 1a 1a 1a _ 1-",
    "15 1-H 1-H 1-H1 1-H 15 1-O",
    "15 1-H 1-H1 1-H1 1-H 15 1-",
    "15 1- 1- 1- 1- 1- 1-",
    "15 1- 1- 1- 1- 1a 1a",
    "11A 1- 1- 1- 12B 19 1-",
    "1- 1- 1- 1- 1- 1- 1-",
])
lv("Up And Down", "Autumn", "sedan", [UP("2"), DN("2")], [
    "2- 2- 2- 2- 2- 2- 2-",
    "2- 2- 2- 2- 2- 2- 2-",
    "22A 2a 3a 3a 2c 2- 2-",
    "2- 2- 2- 2- 15 2- 2-",
    "2- 2- 2- 2- 15 2- 2-",
    "1- 1- 1- 2- 21B 2- 2-",
    "1- 1- 1- 2- 2- 2- 2-",
    "1- 1- 1- 2- 2- 2- 2-",
], new=["Lower"])
lv("Around The Pool", "Desert", "taxi", [B("2x4"), PU("4")], [
    "1- 1- 1- 14B 1- 1- 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "1- 1- 15 1- 1- 1-O 1-O",
    "1- 1- 15 1- 1- 1-O 1-O",
    "0- 0- 15 0- 0- 1-O 1-O",
    "1- 1- 15 1- 1- 1-O 1-O",
    "1- 1- 1- 15 1- 1- 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "1- 1- 1- 11A 1- 1- 1-",
])
lv("Bamboo Bends", "Tropical", "van", [RO("sq", 2)], [
    "1- 1- 1- 1- 1- 1- 14B",
    "1- 1- 1- 1- 1- 1- 15",
    "1- 1- 1- 15 1- 1a 19",
    "1- 1- 1- 13 1a 1- 1-",
    "1- 1- 1- 15 1- 1- 1-",
    "15 1- 1a 19 1- 1- 1-",
    "13 1a 1- 1- 1- 1- 1-",
    "15 1- 1- 1- 1- 1- 1-",
    "11A 1- 1- 1- 1- 1- 1-",
])
lv("Night Harbour", "Night", "boat", [SW("2"), DN("2")], [
    "1- 0- 0- 0- 0- 1- 1-",
    "1- 0- 0- 0- 0- 1- 1-",
    "1- 0- 0- 0- 0- 14B 1-",
    "1- 1- 1- 1- 1- 15 1-",
    "1- 1- 16 2a 2a 19 1-",
    "1- 1- 1- 1- 1- 1- 1-",
    "12A 1a 1- 1- 1- 15 1-",
    "1- 1- 1- 1- 1- 19 1-",
])

assert len(LV) == 50, len(LV)

def cards_of(d):
    return [Card(t, n, shape or "1", piece) for (t, n, shape, piece) in d["cards"]]

if len(sys.argv) > 1 and sys.argv[1] == "check":
    only = [int(a) for a in sys.argv[2:]]
    for i, d in enumerate(LV):
        if only and i + 1 not in only: continue
        r = solve(d["rows"], cards_of(d))
        tot = sum(c[1] for c in d["cards"])
        print(i + 1, d["title"], "->", r if isinstance(r, str) or r is None else f"ok {len(r)}/{tot}", flush=True)
    sys.exit()

def diff(i): return "Easy" if i < 10 else "Normal" if i < 25 else "Hard" if i < 40 else "Expert"

def card_cs(c):
    t, n, shape, piece = c
    if t == "Insert": return f'Road("{piece}"{"" if n == 1 else ", " + str(n)})'
    return f'T(ToolType.{t}, {n}, "{shape}")'

out = ["namespace RoadPuzzle", "{",
       "    // Levels 1-50 after the original game (walkthrough 9WQcTWxkuhE): same order, worlds, vehicles and the original's",
       "    // cards (road pieces, bomb / copy / hand / rotate / swap / push patterns, raise / lower), maps turned for portrait.",
       "    // Generated by Tools/levels2.py (python levels2.py out.cs); verified solvable with Tools/cardsim.py.",
       "    public static partial class LevelLibrary", "    {", "        static readonly LevelDef[] Classic =", "        {"]
for i, d in enumerate(LV):
    out.append(f"            // {i + 1}")
    out.append("            new LevelDef")
    out.append("            {")
    veh = f', vehicle = "{d["vehicle"]}"' if d["vehicle"] else ""
    out.append(f'                title = "{d["title"]}", theme = "{d["theme"]}", difficulty = Difficulty.{diff(i)}{veh},')
    if d["new"]: out.append("                newTools = new[] { " + ", ".join(f"ToolType.{t}" for t in d["new"]) + " },")
    if d["note"]: out.append(f'                note = "{d["note"]}",')
    out.append("                tools = new[] { " + ", ".join(card_cs(c) for c in d["cards"]) + " },")
    out.append("                rows = new[]")
    out.append("                {")
    for r in d["rows"]: out.append(f'                    "{r}",')
    out.append("                },")
    out.append("            },")
out += ["        };", "    }", "}"]
open(sys.argv[1], "w").write("\n".join(out) + "\n")
print("ok", len(LV))
