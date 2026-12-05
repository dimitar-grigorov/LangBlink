namespace LangBlink.Indicator;

// A colour per language that never moves: it comes from the language alone, not from the layout list, so adding a
// layout or moving to another PC keeps it. Colour is a second cue only; the code and the flag always show.
internal static class LanguageColours
{
    public const int Blue = 0, Red = 1, Green = 2, Orange = 3, Purple = 4, Teal = 5, Magenta = 6, Gold = 7, Slots = 8;

    // Per slot: Bright stands out on a dark bubble, Deep on a light one and under white text; both reach 4.5:1 there.
    public static readonly uint[] Bright = [0x4A9BF5, 0xF0605A, 0x3DBE72, 0xF08A3C, 0xB08FE8, 0x2DB5B5, 0xE466B8, 0xE0B43A];
    public static readonly uint[] Deep = [0x0058B8, 0xB3261E, 0x0B7A3E, 0xB04A00, 0x6B48A8, 0x00696E, 0xA8237A, 0x8A6500];

    // The languages of each slot, by their primary subtag. English is blue and nothing else is; languages often
    // installed together sit apart (RU and UK, DE and FR, ES and CA). Space-separated words: a switch costs 6 KB more.
    static readonly string[] Table =
    [
        " en ",
        " ru tr zh ca da ka lv id mk pt cy hr th gu ",
        " bg it ar ur ga bn sw ps be eu uz tt zu hu ",
        " de hi hy af ",
        " fr sr ta et is sk ",
        " he el fi az ko kk cs gl mr ms ba ",
        " fa prs ja nb nn no sq pa pl ",
        " uk es sv lt nl ro te ky am vi sl ",
    ];

    // A language the table does not list takes one of the other slots by its FNV-1a hash.
    public static int Slot(string tag)
    {
        int end = tag.IndexOf('-');
        string language = (end < 0 ? tag : tag[..end]).ToLowerInvariant();
        string word = " " + language + " ";
        for (int slot = 0; slot < Slots; slot++)
            if (Table[slot].Contains(word, StringComparison.Ordinal))
                return slot;
        uint hash = 2166136261;
        foreach (char c in language)
            hash = (hash ^ c) * 16777619;
        return 1 + (int)(hash % (Slots - 1));
    }

    // For a bar or a ring: the tone that stands out more on this background.
    public static uint Accent(string tag, uint background)
    {
        int slot = Slot(tag);
        return BubbleColours.Contrast(Bright[slot], background) >= BubbleColours.Contrast(Deep[slot], background)
            ? Bright[slot] : Deep[slot];
    }

    // For a tinted background.
    public static uint Fill(string tag) => Deep[Slot(tag)];
}
