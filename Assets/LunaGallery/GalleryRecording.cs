using UnityEngine;

namespace Luna.Gallery
{
    public enum GalleryCue
    {
        Draw = 0,
        Blade = 1,
        Whip = 2,
        Greatsword = 3,
        Wind = 4,
        Sweep = 5,
        Slice = 6,
        Cut = 7,
        Block = 8,
        Shield = 9,
        Shatter = 10,
        Pull = 11,
        Aim = 12,
        Loose = 13,
        Snap = 14,
        Pierce = 15,
        Blaze = 16,
        Arrow = 17,
        Shaft = 18,
        Evade = 19,
        Dash = 20,
        Gather = 21,
        Spark = 22,
        Bless = 23,
        Ward = 24,
        Fire = 25,
        Burn = 26,
        Frost = 27,
        Ice = 28,
        Crystal = 29,
        Bolt = 30,
        Shock = 31,
        Thunder = 32,
        Gust = 33,
        Gale = 34,
        Stone = 35,
        Quake = 36,
        Star = 37,
        Nova = 38,
        Thud = 39,
        Knock = 40,
        Crush = 41,
        Finish = 42,
        Break = 43,
        Death = 44,
        Pop = 45,
        Bubble = 46,
        Splash = 47,
        Shell = 48,
        ShellAlt = 49,
        ShellBreak = 50,
        Armor = 51,
        Grunt = 52,
        Hurt = 53,
        Fall = 54,
        Curse = 55,
        Spirit = 56,
        Wail = 57,
        Bite = 58,
        Claw = 59,
        Beast = 60,
        Howl = 61,
        Arrival = 62,
        Snarl = 63,
        Growl = 64,
        Enrage = 65,
        DragonDeath = 66,
        Flame = 67,
    }

    [System.Serializable]
    public struct GalleryRecording
    {
        public GalleryCue cue;
        public AudioClip clip;
        public float offset,gain;
    }
}
