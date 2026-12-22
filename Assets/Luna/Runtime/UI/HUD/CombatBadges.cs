using System.Collections.Generic;
using Luna.Combat;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.UI
{
    // 挂在现有血条旁，按需创建并随血条复用。短控优先；自己可引爆的火种单独计数。
    internal sealed class CombatBadges
    {
        sealed class Chip
        {
            internal Image Panel, Gauge;
            internal Text Label;
            internal int Key = -1;
        }

        readonly RectTransform parent;
        readonly bool small, left;
        readonly Chip[] chips;
        readonly ClientBuffState[] slots;
        readonly int[] stacks;
        readonly int[] ranks;

        public CombatBadges(RectTransform anchor, int capacity, bool compact = false, bool alignLeft = false)
        {
            parent = anchor;
            small = compact;
            left = alignLeft;
            chips = new Chip[capacity];
            slots = new ClientBuffState[capacity];
            stacks = new int[capacity];
            ranks = new int[capacity];
        }

        Chip Create()
        {
            var panel = new GameObject("Effect",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            panel.transform.SetParent(parent,false);
            panel.raycastTarget = false;
            panel.color = new Color(.04f,.045f,.08f,.92f);
            var label = LunaUiFactory.CreateText(panel.transform,"State","",small?11:13,FontStyle.Bold,
                TextAnchor.MiddleCenter,Color.white);
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            LunaUiFactory.Stretch(label.rectTransform,0,0,0,2);
            var line = new GameObject("Time",typeof(RectTransform),typeof(Image)).GetComponent<Image>();
            line.transform.SetParent(panel.transform,false);
            line.raycastTarget = false;
            var rect = line.rectTransform;
            rect.anchorMin = rect.pivot = Vector2.zero;
            rect.anchorMax = Vector2.right;
            rect.sizeDelta = new Vector2(0,2);
            rect.anchoredPosition = Vector2.zero;
            return new Chip { Panel=panel, Label=label, Gauge=line };
        }

        static uint Kind(uint id) => id >= 1210 && id <= 1212 ? 1210u : id;
        static int Rank(uint id) => id switch
        {
            1208 => 100, 1114 => 95, 1002 => 90, 1210 => 85, 1206 => 80, 1204 => 75, _ => 50
        };
        static string ShortName(uint id) => id switch
        {
            1208 => "眩晕", 1114 => "破防", 1206 => "易伤", 1210 or 1002 => "灼烧",
            1001 or 1201 or 1202 or 1203 => "减速", 1204 => "鬼火", 1205 => "替身",
            1003 => "护盾", 1004 => "鹰眼", 1005 => "镜返", 1006 => "剑影",
            _ => CombatClient.FormatBuffName(id)
        };

        static Color Ink(uint id) => id switch
        {
            1208 or 1114 => new Color(1,.86f,.33f),
            1210 or 1002 => new Color(1,.52f,.30f),
            1206 => new Color(.93f,.67f,1),
            1201 or 1202 or 1203 or 1001 => new Color(.43f,.85f,1),
            _ => new Color(.49f,1,.76f)
        };

        public void Show(CombatStateStore state, ulong id, ulong me)
        {
            int count=0;
            float now=Time.unscaledTime;
            if (state.EntityBuffs.TryGetValue(id,out var list))
            {
                foreach (var b in list)
                {
                    if (b.ExpireUnscaledTime <= now) continue;
                    uint key=Kind(b.BuffId);
                    // 别人的咒和火种不加入本人的引爆提示。
                    if ((key==1206 || key==1210) && b.Owner!=me) continue;
                    int j=0;
                    while (j<count && Kind(slots[j].BuffId)!=key) j++;
                    if (j<count)
                    {
                        if (key==1210) stacks[j]++;
                        if (slots[j].ExpireUnscaledTime < b.ExpireUnscaledTime) slots[j]=b;
                        continue;
                    }
                    int r=Rank(key);
                    if (count==slots.Length && r<=ranks[count-1]) continue;
                    j=Mathf.Min(count,slots.Length-1);
                    for (;j>0 && ranks[j-1]<r;j--)
                    {
                        slots[j]=slots[j-1]; stacks[j]=stacks[j-1]; ranks[j]=ranks[j-1];
                    }
                    slots[j]=b;
                    stacks[j]=key==1204 ? b.Charges : 1;
                    ranks[j]=r;
                    count=Mathf.Min(count+1,slots.Length);
                }
            }
            float width=small?62:86;
            for (int i=0;i<chips.Length;i++)
            {
                var c=chips[i];
                if (i>=count)
                {
                    if(c!=null && c.Panel.gameObject.activeSelf) c.Panel.gameObject.SetActive(false);
                    slots[i]=null;
                    continue;
                }
                if(c==null) chips[i]=c=Create();
                if(!c.Panel.gameObject.activeSelf) c.Panel.gameObject.SetActive(true);
                float x=(i-(count-1)*.5f)*(width+3);
                if(left) x=i*(width+3)+width*.5f-parent.rect.width*.5f;
                var panel=c.Panel.rectTransform;
                panel.sizeDelta=new Vector2(width,small?17:21);
                panel.anchoredPosition=new Vector2(x,0);
                var b=slots[i];
                uint kind=Kind(b.BuffId);
                float time=b.ExpireUnscaledTime-now;
                int tenths=Mathf.CeilToInt(time*10);
                int token=((int)kind*10+stacks[i])*10000+tenths;
                if (token!=c.Key)
                {
                    c.Key=token;
                    string prefix=stacks[i]>1 ? "×"+stacks[i] : "";
                    string suffix=kind==1210 && !small ? " F" : "";
                    c.Label.text=$"{ShortName(kind)}{prefix} {tenths*.1f:0.0}{suffix}";
                    c.Label.color=c.Gauge.color=Ink(kind);
                }
                c.Gauge.rectTransform.localScale=new Vector3(Mathf.Clamp01(time/b.Duration),1,1);
            }
        }
    }
}
