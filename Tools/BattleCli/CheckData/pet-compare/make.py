"""기사와 펫 조합을 지금 판에 얹은 비교용 판을 만든다. PartyAssemblerTests 가 조립 결과와 같은지 본다.

사용: python3 Tools/BattleCli/CheckData/pet-compare/make.py (저장소 루트에서)
"""
import json
import os

ROOT = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(ROOT, "..", "..", "..", "..", "Assets", "Data", "Battle")
BASES = ["boss-battle", "sample-battle"]
LOADOUTS = {
    "none": [None, None, None],
    "freya": ["pet_freya", None, None],
    "moss": ["pet_moss", None, None],
    "pebble": ["pet_pebble", None, None],
    "all": ["pet_freya", "pet_moss", "pet_pebble"],
}


def load(name):
    with open(os.path.join(DATA, name), encoding="utf-8") as f:
        return json.load(f)


def main():
    knight = next(c for c in load("characters.json") if c["id"] == "char_knight")
    pets = {p["id"]: p for p in load("pets.json")}
    for base in BASES:
        battle = load(base + ".json")
        for name, slots in LOADOUTS.items():
            player = dict(battle["player"])
            player["sourceId"] = knight["id"]
            player["stats"] = knight["baseStats"]
            player["initialEnergy"] = knight["initialEnergy"]
            player["modifiers"] = [
                {"stat": m["stat"], "kind": m["kind"], "value": m["baseValue"], "source": "Pet", "sourceId": slot}
                for slot, pet in enumerate(slots) if pet for m in pets[pet]["modifiers"]
            ]
            out = dict(battle)
            out["battleId"] = battle["battleId"] + "_pet_" + name
            out["player"] = player
            out["companions"] = [
                {"slot": slot, "petId": pet, "skills": [pets[pet]["battleSkillId"]]} for slot, pet in enumerate(slots) if pet
            ]
            with open(os.path.join(ROOT, base + "-" + name + ".json"), "w", encoding="utf-8") as f:
                json.dump(out, f, ensure_ascii=False, indent=4)
                f.write("\n")


if __name__ == "__main__":
    main()
