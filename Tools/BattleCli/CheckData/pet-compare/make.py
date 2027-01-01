"""기사와 펫 조합을 지금 판에 얹은 비교용 판과, 펫 셋이 선 전투 화면용 판(Assets/Data/Battle/pet-*-battle.json)을 만든다.
PartyAssemblerTests 가 조립 결과와 같은지 본다.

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


# 전투 화면용: 적 5마리 판(skill-battle 의 적)과 보스 판에 펫 셋. 플레이어는 비교용 판과 같은 기사다.
SCREEN = {"pet-five-battle": "skill-battle", "pet-boss-battle": "boss-battle"}


def knight_battle(battle, knight, pets, slots, battle_id):
    player = {
        "sourceId": knight["id"],
        "stats": knight["baseStats"],
        "modifiers": [
            {"stat": m["stat"], "kind": m["kind"], "value": m["baseValue"], "source": "Pet", "sourceId": slot}
            for slot, pet in enumerate(slots) if pet for m in pets[pet]["modifiers"]
        ],
        "initialEnergy": knight["initialEnergy"],
        "skills": [{"id": s, "source": "Character"} for s in knight["skillIds"]]
        + [{"id": "skill_fireball", "source": "Weapon"}, {"id": "skill_cleave", "source": "Run"}],
    }
    out = {"battleId": battle_id, "speed": battle["speed"], "player": player, "enemies": battle["enemies"]}
    out["companions"] = [{"slot": slot, "petId": pet, "skills": [pets[pet]["battleSkillId"]]} for slot, pet in enumerate(slots) if pet]
    return out


def write(path, battle):
    with open(path, "w", encoding="utf-8") as f:
        json.dump(battle, f, ensure_ascii=False, indent=4)
        f.write("\n")


def main():
    knight = next(c for c in load("characters.json") if c["id"] == "char_knight")
    pets = {p["id"]: p for p in load("pets.json")}
    for name, base in SCREEN.items():
        write(os.path.join(DATA, name + ".json"), knight_battle(load(base + ".json"), knight, pets, LOADOUTS["all"], "b_" + name.replace("-", "_")))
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
