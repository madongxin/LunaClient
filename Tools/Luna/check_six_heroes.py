"""Check the live skill slots against a LunaFramework checkout. Python 3, no Unity import."""
from pathlib import Path
import json
import re
import sys

def check(root, runtime):
    table = root / 'config/tables'
    catalog = (runtime / 'Player/HeroCatalog.cs').read_text(encoding='utf-8-sig')
    skills = json.loads((table / 'skills.json').read_bytes())['skills']
    ids = {x['skill_id']: x for x in skills}
    assert len(ids) == len(skills)
    heroes = json.loads((table / 'heroes.json').read_bytes())['heroes']
    local = re.findall(r'HeroId = (\d+), Profession = ProfessionKind\.(\w+), Gender = (\d+), SkillSetId = (\d+)', catalog)
    assert len(heroes) == len(local) == 6
    jobs = ['Warrior', 'Archer', 'Mage']
    for r in heroes:
        i = r['hero_id']
        assert local[i] == (str(i), jobs[r['profession_id']-1], str(r['gender']), str(r['skill_set_id'])), r
    source = (root / 'interfaces/HeroRules.h').read_text(encoding='utf-8')
    active = [int(n) for n in re.findall(r'\d+',source.split('Skills[3][6] = {')[1].split('};')[0])]
    slots = re.findall(r'new HeroSkillSlot\s*\{(.*?)\}', catalog, re.S)
    assert len(slots) == len(active) == len(set(active)) == 18
    for i,slot in enumerate(slots):
        row = ids[active[i]]
        assert row['profession_id'] == 1+i//6
        for field,key,mul in [('SkillId','skill_id',1),('Cooldown','cooldown_ms',1000),('MpCost','mp_cost',1),('Range','range',1),('Radius','radius',1)]:
            value = float(re.search(r'\b'+field+r' = ([.\d]+)', slot).group(1))
            assert abs(value*mul-row[key])<.001,(active[i],field,value,row[key])
        assert ('IsSelfBuff = true' in slot) == (row['target_type']=='SELF_BUFF')
        assert ('IsGroundTargeted = true' in slot) == (row['target_type']=='CIRCLE')
        assert ('IsQuick = true' in slot) == (i%6==0)
    print('PASS: six identities, 18 unique skill slots, professions, costs, cooldowns, ranges and targeting')

if __name__ == '__main__':
    check(Path(sys.argv[1]), Path.cwd() / 'Assets/Luna/Runtime')

