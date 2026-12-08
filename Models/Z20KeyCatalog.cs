namespace EvgaZ20Controller.Models;

public sealed record Z20KeySpec(
    byte KeyPos,
    string ShortLabel,
    string FullName,
    int Row,
    double WidthUnits,
    double LeftGapUnits,
    int VkCode,
    bool? ExtendedFlag = null,
    bool IsHardwareOnly = false,
    int AltVkCode = 0,
    bool? AltExtendedFlag = null);

public static class Z20KeyCatalog
{
    public static readonly Z20KeySpec[] Keys =
    [
        // Row 0: Function & Media row
        new(0,   "GM",     "Game Mode",       0, 1.00, 0.00, 0x00, null, true),
        new(1,   "Esc",    "Escape",          0, 1.00, 0.25, 0x1B),
        new(2,   "F1",     "F1",              0, 1.00, 0.75, 0x70),
        new(3,   "F2",     "F2",              0, 1.00, 0.00, 0x71),
        new(4,   "F3",     "F3",              0, 1.00, 0.00, 0x72),
        new(5,   "F4",     "F4",              0, 1.00, 0.00, 0x73),
        new(6,   "F5",     "F5",              0, 1.00, 0.50, 0x74),
        new(7,   "F6",     "F6",              0, 1.00, 0.00, 0x75),
        new(8,   "F7",     "F7",              0, 1.00, 0.00, 0x76),
        new(9,   "F8",     "F8",              0, 1.00, 0.00, 0x77),
        new(10,  "F9",     "F9",              0, 1.00, 0.50, 0x78),
        new(11,  "F10",    "F10",             0, 1.00, 0.00, 0x79),
        new(12,  "F11",    "F11",             0, 1.00, 0.00, 0x7A),
        new(13,  "F12",    "F12",             0, 1.00, 0.00, 0x7B),
        new(14,  "PrtSc",  "Print Screen",    0, 1.00, 0.35, 0x2C),
        new(15,  "ScrLk",  "Scroll Lock",     0, 1.00, 0.00, 0x91),
        new(16,  "Pause",  "Pause / Break",   0, 1.00, 0.00, 0x13),
        new(18,  "Prev",   "Media Previous",  0, 1.00, 0.35, 0xB1),
        new(19,  "Play",   "Media Play/Pause",0, 1.00, 0.00, 0xB3),
        new(20,  "Next",   "Media Next",      0, 1.00, 0.00, 0xB0),
        new(118, "Mute",   "Volume Mute",     0, 1.00, 0.00, 0xAD),

        // Row 1: Number row + Nav top + Numpad top
        new(21, "`E1",    "Macro E1",        1, 1.00, 0.00, 0x00, null, true),
        new(22, "` ~",    "Grave / Tilde",   1, 1.00, 0.25, 0xC0),
        new(23, "1",      "1",               1, 1.00, 0.00, 0x31),
        new(24, "2",      "2",               1, 1.00, 0.00, 0x32),
        new(25, "3",      "3",               1, 1.00, 0.00, 0x33),
        new(26, "4",      "4",               1, 1.00, 0.00, 0x34),
        new(27, "5",      "5",               1, 1.00, 0.00, 0x35),
        new(28, "6",      "6",               1, 1.00, 0.00, 0x36),
        new(29, "7",      "7",               1, 1.00, 0.00, 0x37),
        new(30, "8",      "8",               1, 1.00, 0.00, 0x38),
        new(31, "9",      "9",               1, 1.00, 0.00, 0x39),
        new(32, "0",      "0",               1, 1.00, 0.00, 0x30),
        new(33, "- _",    "Minus",           1, 1.00, 0.00, 0xBD),
        new(34, "= +",    "Equals",          1, 1.00, 0.00, 0xBB),
        new(35, "Bksp",   "Backspace",       1, 2.00, 0.00, 0x08),
        new(36, "Ins",    "Insert",          1, 1.00, 0.35, 0x2D, true),
        new(37, "Home",   "Home",            1, 1.00, 0.00, 0x24, true),
        new(38, "PgUp",   "Page Up",         1, 1.00, 0.00, 0x21, true),
        new(39, "Num",    "Num Lock",        1, 1.00, 0.35, 0x90),
        new(40, "/",      "Numpad /",        1, 1.00, 0.00, 0x6F),
        new(41, "*",      "Numpad *",        1, 1.00, 0.00, 0x6A),
        new(42, "-",      "Numpad -",        1, 1.00, 0.00, 0x6D),

        // Row 2: QWERTY row
        new(43, "E2",     "Macro E2",        2, 1.00, 0.00, 0x00, null, true),
        new(44, "Tab",    "Tab",             2, 1.50, 0.25, 0x09),
        new(45, "Q",      "Q",               2, 1.00, 0.00, 0x51),
        new(46, "W",      "W",               2, 1.00, 0.00, 0x57),
        new(47, "E",      "E",               2, 1.00, 0.00, 0x45),
        new(48, "R",      "R",               2, 1.00, 0.00, 0x52),
        new(49, "T",      "T",               2, 1.00, 0.00, 0x54),
        new(50, "Y",      "Y",               2, 1.00, 0.00, 0x59),
        new(51, "U",      "U",               2, 1.00, 0.00, 0x55),
        new(52, "I",      "I",               2, 1.00, 0.00, 0x49),
        new(53, "O",      "O",               2, 1.00, 0.00, 0x4F),
        new(54, "P",      "P",               2, 1.00, 0.00, 0x50),
        new(55, "[",      "Left Bracket",    2, 1.00, 0.00, 0xDB),
        new(56, "]",      "Right Bracket",   2, 1.00, 0.00, 0xDD),
        new(57, "\\",     "Backslash",       2, 1.50, 0.00, 0xDC),
        new(58, "Del",    "Delete",          2, 1.00, 0.35, 0x2E, true),
        new(59, "End",    "End",             2, 1.00, 0.00, 0x23, true),
        new(60, "PgDn",   "Page Down",       2, 1.00, 0.00, 0x22, true),
        new(61, "7",      "Numpad 7",        2, 1.00, 0.35, 0x67, null, false, 0x24, false),
        new(62, "8",      "Numpad 8",        2, 1.00, 0.00, 0x68, null, false, 0x26, false),
        new(63, "9",      "Numpad 9",        2, 1.00, 0.00, 0x69, null, false, 0x21, false),
        new(64, "+",      "Numpad +",        2, 1.00, 0.00, 0x6B),

        // Row 3: Home row
        new(65, "E3",     "Macro E3",        3, 1.00, 0.00, 0x00, null, true),
        new(66, "Caps",   "Caps Lock",       3, 1.75, 0.25, 0x14),
        new(67, "A",      "A",               3, 1.00, 0.00, 0x41),
        new(68, "S",      "S",               3, 1.00, 0.00, 0x53),
        new(69, "D",      "D",               3, 1.00, 0.00, 0x44),
        new(70, "F",      "F",               3, 1.00, 0.00, 0x46),
        new(71, "G",      "G",               3, 1.00, 0.00, 0x47),
        new(72, "H",      "H",               3, 1.00, 0.00, 0x48),
        new(73, "J",      "J",               3, 1.00, 0.00, 0x4A),
        new(74, "K",      "K",               3, 1.00, 0.00, 0x4B),
        new(75, "L",      "L",               3, 1.00, 0.00, 0x4C),
        new(76, ";",      "Semicolon",       3, 1.00, 0.00, 0xBA),
        new(77, "'",      "Apostrophe",      3, 1.00, 0.00, 0xDE),
        new(78, "Enter",  "Enter",           3, 2.25, 0.00, 0x0D, false),
        new(79, "4",      "Numpad 4",        3, 1.00, 3.70, 0x64, null, false, 0x25, false),
        new(80, "5",      "Numpad 5",        3, 1.00, 0.00, 0x65, null, false, 0x0C, false),
        new(81, "6",      "Numpad 6",        3, 1.00, 0.00, 0x66, null, false, 0x27, false),

        // Row 4: Shift row
        new(82, "E4",     "Macro E4",        4, 1.00, 0.00, 0x00, null, true),
        new(83, "LShift", "Left Shift",      4, 2.25, 0.25, 0xA0),
        new(84, "Z",      "Z",               4, 1.00, 0.00, 0x5A),
        new(85, "X",      "X",               4, 1.00, 0.00, 0x58),
        new(86, "C",      "C",               4, 1.00, 0.00, 0x43),
        new(87, "V",      "V",               4, 1.00, 0.00, 0x56),
        new(88, "B",      "B",               4, 1.00, 0.00, 0x42),
        new(89, "N",      "N",               4, 1.00, 0.00, 0x4E),
        new(90, "M",      "M",               4, 1.00, 0.00, 0x4D),
        new(91, ",",      "Comma",           4, 1.00, 0.00, 0xBC),
        new(92, ".",      "Period",          4, 1.00, 0.00, 0xBE),
        new(93, "/",      "Slash",           4, 1.00, 0.00, 0xBF),
        new(94, "RShift", "Right Shift",     4, 2.75, 0.00, 0xA1),
        new(96, "↑",      "Arrow Up",        4, 1.00, 1.35, 0x26, true),
        new(98, "1",      "Numpad 1",        4, 1.00, 1.35, 0x61, null, false, 0x23, false),
        new(99, "2",      "Numpad 2",        4, 1.00, 0.00, 0x62, null, false, 0x28, false),
        new(100,"3",      "Numpad 3",        4, 1.00, 0.00, 0x63, null, false, 0x22, false),
        new(101,"Ent",    "Numpad Enter",    4, 1.00, 0.00, 0x0D, true),

        // Row 5: Bottom row
        new(102,"E5",     "Macro E5",        5, 1.00, 0.00, 0x00, null, true),
        new(103,"LCtrl",  "Left Ctrl",       5, 1.25, 0.25, 0xA2),
        new(104,"Win",    "Left Windows",    5, 1.25, 0.00, 0x5B),
        new(105,"LAlt",   "Left Alt",        5, 1.25, 0.00, 0xA4),
        new(106,"Space",  "Spacebar",        5, 6.25, 0.00, 0x20),
        new(107,"RAlt",   "Right Alt",       5, 1.25, 0.00, 0xA5),
        new(108,"FN",     "FN Key",          5, 1.25, 0.00, 0x00, null, true),
        new(109,"Menu",   "Context Menu",    5, 1.25, 0.00, 0x5D),
        new(110,"RCtrl",  "Right Ctrl",      5, 1.25, 0.00, 0xA3),
        new(111,"←",      "Arrow Left",      5, 1.00, 0.35, 0x25, true),
        new(112,"↓",      "Arrow Down",      5, 1.00, 0.00, 0x28, true),
        new(113,"→",      "Arrow Right",     5, 1.00, 0.00, 0x27, true),
        new(114,"0",      "Numpad 0",        5, 2.00, 0.35, 0x60, null, false, 0x2D, false),
        new(115,".",      "Numpad .",        5, 1.00, 0.00, 0x6E, null, false, 0x2E, false)
    ];

    public static Z20KeySpec? FindByKeyPos(byte keyPos) =>
        Keys.FirstOrDefault(k => k.KeyPos == keyPos);

    public static Z20KeySpec? FindByHook(int vkCode, int scanCode, bool isExtended)
    {
        if (vkCode == 0)
            return null;

        // Disambiguate Enter vs Numpad Enter
        if (vkCode == 0x0D)
            return FindByKeyPos(isExtended ? (byte)101 : (byte)78);

        // First try primary VK + ExtendedFlag match
        foreach (var k in Keys)
        {
            if (k.VkCode == vkCode && (!k.ExtendedFlag.HasValue || k.ExtendedFlag.Value == isExtended))
                return k;
        }

        // Fallback to alternate VK (e.g. Numpad keys with NumLock OFF)
        foreach (var k in Keys)
        {
            if (k.AltVkCode != 0 && k.AltVkCode == vkCode && (!k.AltExtendedFlag.HasValue || k.AltExtendedFlag.Value == isExtended))
                return k;
        }

        // Generic Shift/Ctrl/Alt fallback if OS ever passes non-sided VK
        return vkCode switch
        {
            0x10 => FindByKeyPos(scanCode == 0x36 ? (byte)94 : (byte)83),
            0x11 => FindByKeyPos(isExtended ? (byte)110 : (byte)103),
            0x12 => FindByKeyPos(isExtended ? (byte)107 : (byte)105),
            _ => null
        };
    }
}
