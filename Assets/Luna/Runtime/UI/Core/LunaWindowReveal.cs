using System.Collections;
using Luna.Player;
using UnityEngine;

namespace Luna.UI
{
    // 使用原图 UV，四周内缩以免双线性采样读到相邻图标。
    internal static class LunaIllustrations
    {
        static readonly Texture2D Faces = Resources.Load<Texture2D>("LunaPortraits");
        static readonly Texture2D Abilities = Resources.Load<Texture2D>("LunaAbilities");

        static Rect Cell(int index, int columns, int rows)
        {
            const float inset = .022f;
            return new Rect((index % columns + inset) / columns,
                (rows - 1 - index / columns + inset) / rows,
                (1 - 2 * inset) / columns, (1 - 2 * inset) / rows);
        }

        public static Texture2D Portrait(HeroDefinition hero, out Rect uv)
        {
            uv = new Rect(0,0,1,1);
            return hero == null ? null : Resources.Load<Texture2D>(hero.PortraitResourcePath);
        }

        public static Texture2D Skill(HeroSkillSlot skill, int slot, out Rect uv)
        {
            // 按职业和栏位选取现有图集中的对应武器、元素和防御图标。
            int index = skill.SkillId switch
            {
                101=>1,112=>0,113=>4,103=>3,115=>7,116=>6,
                301=>9,302=>10,303=>11,304=>12,307=>15,306=>14,
                401=>4,402=>2,403=>5,404=>13,405=>7,406=>6,_=>-1
            };
            if (Abilities && index >= 0)
            {
                uv = Cell(index, 4, 4);
                return Abilities;
            }
            uv = new Rect(0, 0, 1, 1);
            return null;
        }
    }

    // 不接管窗口开关、交互和遮罩。关闭时立即复位，连续重开不会叠加缩放。
    [DisallowMultipleComponent]
    public sealed class LunaWindowReveal : MonoBehaviour
    {
        CanvasGroup group;
        Vector3 restingScale;

        void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (!TryGetComponent(out group)) group = gameObject.AddComponent<CanvasGroup>();
            restingScale = transform.localScale;
            StartCoroutine(Reveal());
            if (Time.frameCount > 1) StartCoroutine(PlayOpen());
        }

        IEnumerator PlayOpen()
        {
            // 工厂创建后立即隐藏的预构建窗口不应发声。
            yield return null;
            LunaUiChimes.Play(LunaUiChimes.Cue.Open);
        }

        IEnumerator Reveal()
        {
            for (float t = 0; t < 1; t += Time.unscaledDeltaTime / .2f)
            {
                float u = 1 - t;
                group.alpha = Mathf.Lerp(.18f, 1, 1 - u * u * u);
                transform.localScale = restingScale * (1 + .075f * u * u * (2 * t - 1));
                yield return null;
            }
            Restore();
        }

        void OnDisable()
        {
            StopAllCoroutines();
            Restore();
        }

        void Restore()
        {
            if (!group) return;
            group.alpha = 1;
            transform.localScale = restingScale;
        }
    }
}
