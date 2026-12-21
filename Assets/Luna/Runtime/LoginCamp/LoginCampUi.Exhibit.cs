using System;
using Luna.Player;
using Luna.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampUi
    {
        internal Action<int, int, bool> OnExhibit;
        readonly Button[] _paths = new Button[3], _styles = new Button[2];
        readonly RawImage[] _runes = new RawImage[6];
        readonly Text[] _runeLabels = new Text[6];
        readonly Image[] _runeLines = new Image[6];
        Text _oath, _portraitName, _school, _moveName, _use, _cost, _linkCaption;
        int _exhibitHero, _exhibitSlot;
        static readonly int[,] Templates = { {0,1}, {3,2}, {4,5} };
        static readonly string[] Oaths = {
            "以盾接招，以剑还击。压近敌人，打空韧性，再以落刃收尾。",
            "在十二至二十米间游走。用箭雨封路，等敌人露出破绽再一箭收割。",
            "用冰矛减速，再引雷或降下星陨。敌人近身时，用晶簇削韧。"
        };
        static readonly string[] Links = {
            "连携    1   /   2   /   3      近身破防",
            "连携    1   /   3   /   2      穿透射击",
            "连携    1   /   2   /   3      冰雷共鸣"
        };

        void BuildExhibit(Transform root)
        {
            Text Caption(Transform p, string id, string label, int size, Color c, int x, int y, int w, int h)
            {
                var t = LunaUiFactory.CreateText(p, id, label, size, FontStyle.Bold, TextAnchor.MiddleLeft, c);
                LunaUiFactory.SetAnchorTopLeft(t.rectTransform, x, -y, w, h);
                return t;
            }
            var gold = LunaTheme.Gold;
            var ink = LunaTheme.Ink;
            var intro = LunaUiFactory.CreatePanel(root, "MoonAtlas", LunaTheme.Part.Window, new Vector2(438, 492), true);
            intro.anchorMin = intro.anchorMax = intro.pivot = new Vector2(0,.55f);
            intro.anchoredPosition = new Vector2(52, 24);
            Caption(root,"Masthead","L U N A    W O R L D",36,ink,62,42,530,52);
            Caption(root,"Chapter","月  影  之  誓     /     职  业  试  演",19,gold,64,98,530,34);
            Caption(intro,"Legend","01     选 择 职 业",18,gold,34,22,360,36);
            string[] jobs = { "剑 士", "弓箭手", "魔法师" };
            for (int i = 0; i < 3; i++)
            {
                int j = i;
                _paths[j] = LunaUiFactory.CreateButton(intro,"Path"+i,jobs[i],LunaTheme.Part.ButtonDark,
                    new Vector2(120,56),()=>Exhibit(Templates[j,HeroCatalog.Get(_exhibitHero).Gender],0,false),20);
                LunaUiFactory.SetAnchorTopLeft(_paths[j].GetComponent<RectTransform>(),32+i*126,-70,120,56);
            }
            _portraitName = Caption(intro,"Name","",35,ink,36,145,360,52);
            for (int i = 0; i < 2; ++i)
            {
                int j = i;
                _styles[i] = LunaUiFactory.CreateButton(intro,"Style"+i,i==0?"男":"女",LunaTheme.Part.ButtonDark,
                    new Vector2(57,44),()=>Exhibit(Templates[_exhibitHero/2,j],_exhibitSlot,false),18);
                LunaUiFactory.SetAnchorTopLeft(_styles[i].GetComponent<RectTransform>(),283+64*i,-149,57,44);
            }
            _school = Caption(intro,"School","",20,gold,37,204,366,40);
            _oath = Caption(intro,"ClassIntro","",21,ink,37,252,363,112);
            _linkCaption = Caption(intro,"Chain","",19,gold,37,376,370,42);
            Caption(intro,"Controls","拖动角色旋转   /   点击下方技能试演",17,LunaTheme.GoldSoft,37,426,380,36);

            var deck = LunaUiFactory.CreatePanel(root,"TechniqueAtlas",LunaTheme.Part.Window,new Vector2(866,252),true);
            deck.anchorMin = deck.anchorMax = new Vector2(.436f,0);
            deck.pivot = new Vector2(.5f,0);
            deck.anchoredPosition = new Vector2(0,28);
            for (int i = 0; i < 6; ++i)
            {
                int k = i;
                var btn = LunaUiFactory.CreateButton(deck,"Exhibit"+i,"",LunaTheme.Part.Slot,new Vector2(88,88),
                    ()=>Exhibit(_exhibitHero,k,true),16);
                LunaUiFactory.SetAnchorTopLeft(btn.GetComponent<RectTransform>(),58+132*i,-21,88,88);
                var go = new GameObject("Rune",typeof(RectTransform),typeof(RawImage));
                go.transform.SetParent(btn.transform,false);
                var rune = _runes[i] = go.GetComponent<RawImage>();
                rune.raycastTarget = false;
                LunaUiFactory.Stretch(rune.rectTransform,6,6,6,6);
                var label = _runeLabels[i] = Caption(deck,"Label"+i,"",17,ink,38+132*i,109,128,28);
                label.alignment = TextAnchor.MiddleCenter;
                var line = _runeLines[i] = LunaUiFactory.CreateSpriteImage(deck,"Accent"+i,null,false);
                LunaUiFactory.SetAnchorTopLeft(line.rectTransform,51+132*i,-141,102,3);
            }
            _moveName = Caption(deck,"Move","",24,gold,39,152,303,35);
            _cost = Caption(deck,"Cost","",18,LunaTheme.GoldSoft,330,152,493,35);
            _cost.alignment = TextAnchor.MiddleRight;
            _use = Caption(deck,"SkillIntro","",19,ink,40,186,790,46);
        }

        internal void Exhibit(int id, int index, bool play)
        {
            if (id < 0 || id >= 6 || index < 0 || index >= 6 || !_oath) return;
            _exhibitHero = id;
            _exhibitSlot = index;
            var h = HeroCatalog.Get(id);
            int job = id/2;
            _portraitName.text = h.DisplayName;
            _school.text = h.WeaponName+"    /    "+h.RoleTag;
            _oath.text = Oaths[job];
            _linkCaption.text = Links[job];
            for (int i=0;i<3;i++)
                LunaTheme.ApplyButton(_paths[i], i==job ? LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
            for (int i=0;i<2;i++)
                LunaTheme.ApplyButton(_styles[i], i==h.Gender ? LunaTheme.Part.Primary : LunaTheme.Part.ButtonDark);
            for (int i=0;i<6;i++)
            {
                var skill = h.SkillSlots[i];
                _runes[i].texture = LunaIllustrations.Skill(skill,i,out var uv);
                _runes[i].uvRect = uv;
                _runes[i].color = i==index ? Color.white : new Color(.79f,.82f,.9f);
                _runeLines[i].color = i==index ? LunaTheme.Gold : new Color(.55f,.63f,.85f,.24f);
                _runeLabels[i].text = skill.DisplayName;
                _runeLabels[i].color = i==index ? LunaTheme.Gold : LunaTheme.Ink;
            }
            var s = h.SkillSlots[index];
            _moveName.text = $"02    {s.DisplayName}";
            _cost.text = $"[ {s.HotkeyLabel} ]      {s.MpCost} MP     /     冷却 {s.Cooldown:0.##} 秒";
            _use.text = s.Description;
            OnExhibit?.Invoke(id,index,play);
        }
    }
}
