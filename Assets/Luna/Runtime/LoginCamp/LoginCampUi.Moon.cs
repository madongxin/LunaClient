using System;
using Luna.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Luna.LoginCamp
{
    public sealed partial class LoginCampUi
    {
        static readonly Color Pearl = new Color32(250,247,237,255);
        static readonly Color Honey = new Color32(255,216,141,255);
        static readonly Color Mist = new Color32(198,216,238,255);
        static readonly Color Bronze = new Color32(193,164,109,196);
        static readonly Color Abyss = new Color32(8,16,34,250);
        static readonly Color Slate = new Color32(36,54,81,240);
        static readonly Color Edge = new Color32(109,139,169,195);

        static RectTransform Wash(Transform p, string id, Color a, Color b, bool vertical = false)
        {
            var go = new GameObject(id, typeof(RectTransform), typeof(CampWash));
            go.transform.SetParent(p,false);
            var fill = go.GetComponent<CampWash>();
            fill.raycastTarget = false;
            fill.color = a;
            fill.end = b;
            fill.vertical = vertical;
            return fill.rectTransform;
        }

        static Text Inscription(Transform p, string id, string value, int size, Color color,
            int x, int y, int w, int h, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            var t = LunaUiFactory.CreateText(p,id,value,size,bold ? FontStyle.Bold : FontStyle.Normal,align,color,false);
            LunaUiFactory.SetAnchorTopLeft(t.rectTransform,x,-y,w,h);
            return t;
        }

        static Image Rule(Transform parent, int x, int y, int width, int height, Color color)
        {
            var img = LunaUiFactory.CreateSpriteImage(parent,"Inlay",null,false);
            img.color = color;
            LunaUiFactory.SetAnchorTopLeft(img.rectTransform,x,-y,width,height);
            return img;
        }

        static void Jewel(Transform p, int x, int y, int d, Color tint)
        {
            var gem = Rule(p,x,y,d,d,tint).rectTransform;
            gem.pivot = Vector2.one*.5f;
            gem.localRotation = Quaternion.Euler(0,0,45);
        }

        static Button Choice(Transform p, string id, string value, int x, int y, int w, int h,
            Action action, int size = 23)
        {
            var b = LunaUiFactory.CreateButton(p,id,value,LunaTheme.Part.ButtonDark,new Vector2(w,h),action,size);
            LunaUiFactory.SetAnchorTopLeft(b.image.rectTransform,x,-y,w,h);
            b.image.sprite = null;
            b.image.type = Image.Type.Simple;
            b.transition = Selectable.Transition.ColorTint;
            var colors = ColorBlock.defaultColorBlock;
            colors.highlightedColor = colors.selectedColor = Color.white;
            colors.pressedColor = new Color(.8f,.85f,.92f);
            b.colors = colors;
            var label = b.GetComponentInChildren<Text>();
            if (label.TryGetComponent<Shadow>(out var shadow)) shadow.enabled = false;
            Rule(b.transform,0,h-3,w,3,Edge);
            MarkChoice(b,false);
            return b;
        }

        static void MarkChoice(Button b, bool selected)
        {
            b.image.color = selected ? new Color32(70,74,86,252) : Slate;
            b.GetComponentInChildren<Text>().color = selected ? Honey : Pearl;
            b.transform.Find("Inlay").GetComponent<Image>().color = selected ? Honey : Edge;
        }
    }
}
