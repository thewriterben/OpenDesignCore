using System.Globalization;
using System.Text;

namespace OpenDesignCore.Runs;

/// <summary>
/// The check on a printer filename a handoff names: the CLI's --print and
/// --upload, the MCP tool's gcodeFilename. Since ADR-0025 the studio's address
/// is the operator's, so this name is the one thing a caller still chooses.
/// A human approves the proposal by reading it in the AdvancedStudio dashboard
/// (ADR-0009) and the printer host is then handed the same string, so it may
/// hold nothing that reader cannot see as itself (a character that shows as
/// nothing, reorders the text around it, or ends a line) and no shape that
/// reaches outside the folder it is relative to. The shape is read twice: as
/// given, and once its compatibility characters are folded
/// (<see cref="CompatibilityFold"/>), since a component on the way may fold
/// '．．／' into the '../' it stands for, and a reader may take it for that
/// anyway. A refused name stops the handoff before anything is staged,
/// recorded or sent.
/// </summary>
public static class PrinterFilename
{
    /// <summary>
    /// Throws <see cref="HandoffException"/> naming the first problem with
    /// <paramref name="strName"/>. Null means no file was asked for, and passes.
    /// </summary>
    /// <param name="strName">The filename as the caller gave it.</param>
    /// <param name="strRole">Opens the message, e.g. "The filename to print".</param>
    public static void Check(string? strName, string strRole)
    {
        if (strName is null)
        {
            return;
        }

        string? strWhy = StrRefusal(strName);
        if (strWhy is not null)
        {
            throw new HandoffException(
                $"{strRole} '{StrShow(strName)}' is refused: {strWhy}. "
                + "Give a relative path such as 'part.gcode' or 'jobs/part.gcode'.");
        }
    }

    private static string? StrRefusal(string strName)
    {
        if (string.IsNullOrWhiteSpace(strName))
        {
            return "it is blank";
        }

        // By code point, not by char: a tag character (U+E0000 block) is two
        // chars, each of which alone looks like an ordinary surrogate.
        for (int i = 0; i < strName.Length;)
        {
            if (!Rune.TryGetRuneAt(strName, i, out Rune r))
            {
                return $"it contains U+{(int)strName[i]:X4}, half of a surrogate pair without its other half";
            }

            string? strKind = StrHiddenKind(r);
            if (strKind is not null)
            {
                return $"it contains U+{r.Value:X4}, {strKind}";
            }

            i += r.Utf16SequenceLength;
        }

        string? strShape = StrShapeRefusal(strName);
        if (strShape is not null)
        {
            return strShape;
        }

        string strFolded = CompatibilityFold.StrFold(strName);
        string? strFoldedShape = StrShapeRefusal(strFolded);
        return strFoldedShape is null
            ? null
            : $"it reads as '{StrShow(strFolded)}' once its compatibility characters are folded (Unicode NFKC), and {strFoldedShape}";
    }

    /// <summary>
    /// What kind of character <paramref name="r"/> is, when it is one the
    /// dashboard's reader cannot see as itself; null for any other.
    /// </summary>
    private static string? StrHiddenKind(Rune r) => Rune.GetUnicodeCategory(r) switch
    {
        UnicodeCategory.Control => "a control character",
        UnicodeCategory.Format => "a format character, which shows as nothing or reorders the text around it",
        UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator => "a line break",
        UnicodeCategory.SpaceSeparator when r.Value != ' ' => "a space other than U+0020, which looks like an ordinary space but is not one",
        UnicodeCategory.PrivateUse => "a private-use character, which has no agreed glyph",
        UnicodeCategory.OtherNotAssigned => "a code point Unicode has not assigned",
        _ when BDefaultIgnorable(r.Value) => "a default-ignorable character, which shows as nothing on its own",
        _ when r.Value == 0x2800 => "a blank braille cell, which shows as empty space",
        _ => null,
    };

    /// <summary>
    /// Unicode's Default_Ignorable_Code_Point property, which marks the code
    /// points a renderer shows as nothing when it has no glyph for them: the
    /// ranges of DerivedCoreProperties.txt for Unicode 15.1, the same as
    /// Windows' ICU 15.1 reports. Most are format characters or unassigned,
    /// which <see cref="StrHiddenKind"/> names by category first. The table
    /// catches the rest, which are letters and marks: U+034F COMBINING
    /// GRAPHEME JOINER, the Hangul fillers, two Khmer inherent vowels, and the
    /// variation selectors.
    /// </summary>
    private static readonly (int nFirst, int nLast)[] s_aDefaultIgnorable =
    [
        (0x00AD, 0x00AD), (0x034F, 0x034F), (0x061C, 0x061C), (0x115F, 0x1160),
        (0x17B4, 0x17B5), (0x180B, 0x180F), (0x200B, 0x200F), (0x202A, 0x202E),
        (0x2060, 0x206F), (0x3164, 0x3164), (0xFE00, 0xFE0F), (0xFEFF, 0xFEFF),
        (0xFFA0, 0xFFA0), (0xFFF0, 0xFFF8), (0x1BCA0, 0x1BCA3), (0x1D173, 0x1D17A),
        (0xE0000, 0xE0FFF),
    ];

    private static bool BDefaultIgnorable(int nCodePoint)
    {
        foreach ((int nFirst, int nLast) in s_aDefaultIgnorable)
        {
            if (nCodePoint >= nFirst && nCodePoint <= nLast)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// <paramref name="strName"/> as a message may show it: each character
    /// <see cref="StrHiddenKind"/> names, and each unpaired surrogate, is
    /// written as &lt;U+XXXX&gt;, so the message shows what the name hides and
    /// carries no control sequence into a terminal or log.
    /// </summary>
    private static string StrShow(string strName)
    {
        StringBuilder oShown = new(strName.Length);
        for (int i = 0; i < strName.Length;)
        {
            if (!Rune.TryGetRuneAt(strName, i, out Rune r))
            {
                oShown.Append(CultureInfo.InvariantCulture, $"<U+{(int)strName[i]:X4}>");
                i++;
                continue;
            }

            if (StrHiddenKind(r) is null)
            {
                oShown.Append(strName, i, r.Utf16SequenceLength);
            }
            else
            {
                oShown.Append(CultureInfo.InvariantCulture, $"<U+{r.Value:X4}>");
            }

            i += r.Utf16SequenceLength;
        }

        return oShown.ToString();
    }

    /// <summary>
    /// Why the name's shape is refused, as the clause that follows
    /// "is refused: "; null for a relative path that stays inside the folder it
    /// is relative to and means the same path on a Windows studio as on a
    /// Linux printer host. Runs after the character check, on the name and
    /// then on its fold, so <paramref name="strName"/> is not blank and holds
    /// no control, format or line-break character: no fold holds one, and a
    /// character folds to nothing but a space only if it is a space itself.
    /// It reads characters rather than asking System.IO.Path, whose answer
    /// depends on the OS it runs on: on Linux, Path.IsPathRooted calls
    /// "C:part.gcode" relative.
    /// </summary>
    private static string? StrShapeRefusal(string strName)
    {
        // '/' is the only separator. A Windows studio reads '\' as one and a
        // Linux printer host reads it as a letter, so the two would resolve
        // different paths; ':' starts a drive ("C:part.gcode") or an NTFS
        // stream ("part.gcode:x").
        if (strName.Contains('\\'))
        {
            return "it contains '\\', which a Windows studio reads as a folder separator and a Linux printer host as a letter";
        }

        if (strName.Contains(':'))
        {
            return "it contains ':', which Windows reads as a drive or a hidden stream";
        }

        // The rest of the characters Windows reserves (Microsoft, "Naming
        // Files, Paths, and Namespaces"): a Windows studio could not store a
        // file under the name it showed.
        int iReserved = strName.IndexOfAny(s_aWindowsReserved);
        if (iReserved >= 0)
        {
            return $"it contains '{strName[iReserved]}', which Windows does not allow in a file name";
        }

        if (strName.StartsWith('/'))
        {
            return "it starts at the root, '/', instead of inside its folder";
        }

        // A web page drops a space at the start of a line and shows a run of
        // spaces as one, so the dashboard would show a name other than the one
        // sent; Klipper's M23 strips the spaces around its argument
        // (virtual_sdcard.py, cmd_M23), so the printer would open another.
        if (strName.StartsWith(' '))
        {
            return "it starts with a space, which a web page can hide and Klipper's M23 strips";
        }

        if (strName.Contains("  ", StringComparison.Ordinal))
        {
            return "it has two spaces in a row, which a web page shows as one";
        }

        foreach (string strSegment in strName.Split('/'))
        {
            if (strSegment.Length == 0)
            {
                return "it has an empty segment, from a doubled or trailing '/'";
            }

            if (strSegment == "..")
            {
                return "its '..' segment climbs out of its folder";
            }

            if (strSegment == ".")
            {
                return "it has a '.' segment, which names the folder it is in";
            }

            string? strDevice = StrDeviceName(strSegment);
            if (strDevice is not null)
            {
                return $"its segment '{strSegment}' names the Windows device {strDevice}, not a file";
            }

            // Windows strips trailing dots and spaces from a path's last segment
            // and a single trailing dot from any other: "b." and "b " open "b",
            // "b.\c" opens "b\c" (measured with Path.GetFullPath on Windows). A
            // Windows studio would use a name other than the one approved.
            // Refusing every segment that ends in either is simpler than
            // mirroring those rules, and no printer file needs such a name.
            if (strSegment[^1] is '.' or ' ')
            {
                return $"its segment '{strSegment}' ends in '{strSegment[^1]}', which Windows can strip from a name";
            }
        }

        return null;
    }

    private static readonly char[] s_aWindowsReserved = ['<', '>', '"', '|', '?', '*'];

    /// <summary>
    /// The names Windows keeps for devices, "also ... followed immediately by
    /// an extension", counting the superscript digits as digits (Microsoft,
    /// "Naming Files, Paths, and Namespaces"); and CONIN$ and CONOUT$, which
    /// Windows 8 and later treat the same way (Wine's tests of
    /// RtlIsDosDeviceName_U, dlls/ntdll/tests/path.c, which run on Windows).
    /// </summary>
    private static readonly string[] s_aDeviceNames =
    [
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
        "CONIN$", "CONOUT$",
    ];

    /// <summary>
    /// The device <paramref name="strSegment"/> names, in capitals, or null.
    /// The name is what comes before the first '.', less any spaces at its
    /// end: the same Wine tests expect "c:nul . . :" to name NUL on every
    /// Windows they run on, and "c:prn     " to name PRN before Windows 11.
    /// </summary>
    private static string? StrDeviceName(string strSegment)
    {
        int iDot = strSegment.IndexOf('.');
        string strStem = (iDot < 0 ? strSegment : strSegment[..iDot]).TrimEnd(' ');
        foreach (string strDevice in s_aDeviceNames)
        {
            if (string.Equals(strStem, strDevice, StringComparison.OrdinalIgnoreCase))
            {
                return strDevice;
            }
        }

        return null;
    }
}
