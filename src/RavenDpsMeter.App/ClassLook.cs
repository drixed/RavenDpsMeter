using System.Windows.Media;

namespace RavenDpsMeter.App;

/// <summary>A colour and a sign for every class. The signs are drawn for this program as lines on a 24 x 24 field.</summary>
internal static class ClassLook
{
    public static readonly Color Enemy = Color.FromRgb(0xEE, 0x6C, 0x6C);

    private static readonly (Color Color, Geometry Sign)[] Looks =
    [
        // Vanguard: shield
        Look(0x7FB2E5, "M12,3 L20,6 V12 C20,16.5 16.5,19.5 12,21 C7.5,19.5 4,16.5 4,12 V6 Z"),
        // Berserker: axe
        Look(0xF0A050, "M12,2.5 V21.5 M12,5.5 C9,5.5 7,4.5 5,3 C3,6.5 3,10 5,13.5 C7,12 9,11 12,11 M12,5.5 C15,5.5 17,4.5 19,3 C21,6.5 21,10 19,13.5 C17,12 15,11 12,11"),
        // Destroyer: hammer
        Look(0xC9A27E, "M4,4 H20 V11 H4 Z M10.2,11 V21 H13.8 V11"),
        // Night Ranger: bow
        Look(0x8EA3F2, "M6,3 C14,3 21,10 21,18 M6,3 L21,18 M4,20 L20,4 M15.5,4 H20 V8.5"),
        // Elementalist: crystal
        Look(0xC48BF0, "M12,2.5 L18,9 L12,21.5 L6,9 Z M6,9 H18"),
        // Divine Caster: sun
        Look(0xE8C872, "M12,8 A4,4 0 1 1 12,16 A4,4 0 1 1 12,8 Z M12,2.5 V5 M12,19 V21.5 M2.5,12 H5 M19,12 H21.5 " +
                       "M5.3,5.3 L7,7 M17,17 L18.7,18.7 M5.3,18.7 L7,17 M17,7 L18.7,5.3"),
        // Assassin: dagger
        Look(0xD98CC0, "M7.5,12.5 L14,6 L19.5,4.5 L18,10 L11.5,16.5 M5.5,10.5 L13.5,18.5 M9,15 L4.5,19.5"),
        // Deathbringer: skull
        Look(0x58CBB5, "M12,3 C7,3 4,6.5 4,11 C4,13.5 5,15.5 7,17 V20 H17 V17 C19,15.5 20,13.5 20,11 C20,6.5 17,3 12,3 Z " +
                       "M9,9.8 A1.3,1.3 0 1 0 9,12.4 A1.3,1.3 0 1 0 9,9.8 Z M15,9.8 A1.3,1.3 0 1 0 15,12.4 A1.3,1.3 0 1 0 15,9.8 Z M10.3,17 V20 M13.7,17 V20"),
        // Gunslinger: crosshair
        Look(0x62C6E8, "M12,5 A7,7 0 1 1 12,19 A7,7 0 1 1 12,5 Z M12,2 V8 M12,16 V22 M2,12 H8 M16,12 H22"),
        // Warlord: banner
        Look(0x9CCB6B, "M6,21 V3 M6,4 H19 L15.5,8.5 L19,13 H6")
    ];

    private static readonly (Color Color, Geometry Sign) Unknown =
        Look(0x9AA3AD, "M12,4 A4,4 0 1 1 12,12 A4,4 0 1 1 12,4 Z M4.5,21 C5,16.5 8,15 12,15 C16,15 19,16.5 19.5,21");

    public static Color ColorOf(int classId) => Of(classId).Color;
    public static Geometry SignOf(int classId) => Of(classId).Sign;

    private static (Color Color, Geometry Sign) Of(int classId) =>
        classId > 100 && classId <= 100 + Looks.Length ? Looks[classId - 101] : Unknown;

    private static (Color, Geometry) Look(int rgb, string lines)
    {
        var sign = Geometry.Parse(lines);
        sign.Freeze();
        return (Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), sign);
    }
}
