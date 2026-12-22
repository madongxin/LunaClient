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
            "错身留影，让敌人夹在中间。\n回身重斩，一击打破防御。",
            "在十二至二十米间游走。\n箭雨封路，等对手露出破绽。",
            "给强敌下咒，用闪电分送鬼火。\n等怪物聚拢，引雷点燃战场。"
        };
        static readonly string[] Links = {
            "连携    1   /   2   /   3      近身破防",
            "连携    1   /   3   /   2      穿透射击",
            "分火    R   /   3   /   F      雷火齐鸣"
        };

        void BuildExhibit(Transform root)
        {
            var shade = Wash(root,"MoonAtlas",new Color32(5,14,35,245),new Color32(5,14,35,0));
            shade.anchorMin = Vector2.zero;
            shade.anchorMax = Vector2.up;
            shade.pivot = new Vector2(0,.5f);
            shade.sizeDelta = new Vector2(693,0);
            shade.GetComponent<CampWash>().shoulder = .61f;
            var foot = Wash(root,"Dusk",new Color32(4,12,29,254),new Color32(4,12,29,0),true);
            foot.anchorMin = foot.pivot = Vector2.zero;
            foot.anchorMax = Vector2.right;
            foot.sizeDelta = new Vector2(0,402);
            var intro = new GameObject("Profession",typeof(RectTransform)).GetComponent<RectTransform>();
            intro.SetParent(root,false);
            intro.anchorMin = intro.anchorMax = intro.pivot = new Vector2(0,.5f);
            intro.sizeDelta = new Vector2(450,515);
            intro.anchoredPosition = new Vector2(71,65);

            Inscription(root,"Masthead","L U N A   W O R L D",38,Pearl,70,50,534,65,TextAnchor.MiddleLeft,true);
            Rule(root,72,140,65,2,Bronze);
            Jewel(root,149,141,9,Honey);
            Inscription(root,"Chapter","月 影 之 誓",21,Honey,173,119,320,41);
            Inscription(intro,"Legend","职  业  试  演",22,Honey,0,0,390,38);
            string[] jobs = { "剑 士", "弓箭手", "魔法师" };
            for (int i = 0; i < 3; i++)
            {
                int j = i;
                _paths[j] = Choice(intro,"Path"+i,jobs[i],i*134,54,126,62,
                    ()=>Exhibit(Templates[j,HeroCatalog.Get(_exhibitHero).Gender],0,false),24);
            }
            _portraitName = Inscription(intro,"Name","",50,Pearl,0,153,256,80,TextAnchor.MiddleLeft,true);
            for (int i=0; i<2; ++i)
            {
                int j=i;
                _styles[i] = Choice(intro,"Style"+i,i==0?"男":"女",272+64*i,169,58,53,
                    ()=>Exhibit(Templates[_exhibitHero/2,j],_exhibitSlot,false));
            }
            _school = Inscription(intro,"School","",24,Honey,2,238,425,42);
            var rule = Wash(intro,"Divider",Bronze,Color.clear);
            LunaUiFactory.SetAnchorTopLeft(rule,2,-300,414,2);
            _oath = Inscription(intro,"ClassIntro","",25,Pearl,2,318,407,115);
            _oath.lineSpacing = 1.32f;
            _linkCaption = Inscription(intro,"Chain","",22,Honey,2,429,441,47);
            Rule(intro,2,489,36,2,Bronze);
            Inscription(intro,"Controls","拖动旋转角色    /    点击技能试演",21,Mist,2,495,450,42);

            var deck = Wash(root,"TechniqueAtlas",new Color32(7,14,31,235),new Color32(8,18,38,186),true);
            deck.anchorMin = deck.anchorMax = new Vector2(.44f,0);
            deck.pivot = new Vector2(.5f,0);
            deck.sizeDelta = new Vector2(902,242);
            deck.anchoredPosition = new Vector2(0,22);
            Rule(deck,0,0,902,2,Bronze);
            Jewel(deck,0,1,10,Honey);
            Jewel(deck,902,1,10,Honey);
            for(int i=0;i<6;++i)
            {
                int k=i, x=35+i*140;
                var btn=Choice(deck,"Exhibit"+i,"",x,14,132,125,()=>Exhibit(_exhibitHero,k,true));
                btn.image.color = Color.clear;
                btn.transform.Find("Inlay").gameObject.SetActive(false);
                var rune=new GameObject("Rune",typeof(RectTransform),typeof(RawImage)).GetComponent<RawImage>();
                rune.transform.SetParent(btn.transform,false);
                _runes[i]=rune;
                rune.raycastTarget=false;
                LunaUiFactory.SetAnchorTopLeft(rune.rectTransform,24,-4,84,84);
                _runeLabels[i]=Inscription(btn.transform,"Label"+i,"",21,Pearl,0,89,132,34,TextAnchor.MiddleCenter);
                _runeLines[i]=Rule(deck,x+6,141,120,4,Edge);
            }
            _moveName=Inscription(deck,"Move","",27,Honey,41,149,300,42,TextAnchor.MiddleLeft,true);
            _cost=Inscription(deck,"Cost","",21,Mist,343,149,516,42,TextAnchor.MiddleRight);
            _use=Inscription(deck,"SkillIntro","",21,Pearl,41,191,820,43);
            _use.resizeTextForBestFit = true;
            _use.resizeTextMinSize = 18;
            _use.resizeTextMaxSize = 21;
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
                MarkChoice(_paths[i],i==job);
            for (int i=0;i<2;i++)
                MarkChoice(_styles[i],i==h.Gender);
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
            _moveName.text = s.DisplayName;
            _cost.text = $"[ {s.HotkeyLabel} ]      {s.MpCost} MP     /     冷却 {s.Cooldown:0.##} 秒";
            _use.text = s.Description;
            OnExhibit?.Invoke(id,index,play);
        }
    }
}
