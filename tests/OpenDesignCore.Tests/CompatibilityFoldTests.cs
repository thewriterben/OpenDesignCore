using System.Globalization;
using System.Text;
using OpenDesignCore.Runs;
using Xunit;

namespace OpenDesignCore.Tests;

/// <summary>
/// <see cref="CompatibilityFold"/> is a table because the shipped executables
/// run with InvariantGlobalization, under which string.Normalize returns its
/// input unchanged. The test host runs with ICU, so here the table is held to
/// ICU's NFKC. Unicode's normalization stability policy fixes a character's
/// decomposition once it is assigned
/// (https://www.unicode.org/policies/stability_policy.html), so any ICU at or
/// past the Unicode version of .NET's character data gives the same table.
/// </summary>
public sealed class CompatibilityFoldTests
{
    /// <summary>
    /// For every code point .NET's character data assigns, the table gives
    /// ICU's NFKC of it where that differs from it and holds an ASCII
    /// character, and nothing elsewhere. On a difference the message ends with
    /// the rows ICU gives, written as the table is, to paste over it.
    /// </summary>
    [Fact]
    public void TheTableIsIcuNfkcForEveryAssignedCodePoint()
    {
        Assert.True(
            "．".Normalize(NormalizationForm.FormKC) == ".",
            "This test needs ICU, and this test host runs with invariant globalization, where string.Normalize returns its input unchanged.");

        List<(int nCodePoint, string strFold)> aIcu = [];
        List<string> aDifferences = [];
        for (int nCodePoint = 0; nCodePoint <= 0x10FFFF; nCodePoint++)
        {
            if (!Rune.IsValid(nCodePoint) || Rune.GetUnicodeCategory(new Rune(nCodePoint)) == UnicodeCategory.OtherNotAssigned)
            {
                continue;
            }

            string strText = char.ConvertFromUtf32(nCodePoint);
            string strNfkc = strText.Normalize(NormalizationForm.FormKC);
            string? strIcu = strNfkc != strText && strNfkc.Any(char.IsAscii) ? strNfkc : null;
            if (strIcu is not null)
            {
                aIcu.Add((nCodePoint, strIcu));
            }

            string? strTable = CompatibilityFold.StrFoldOf(nCodePoint);
            if (strTable != strIcu)
            {
                aDifferences.Add($"U+{nCodePoint:X4}: ICU gives {StrShown(strIcu)}, the table {StrShown(strTable)}");
            }
        }

        if (aDifferences.Count > 0)
        {
            Assert.Fail(
                $"Code points that fold differently in the table and in ICU: {aDifferences.Count}. The first {Math.Min(aDifferences.Count, 20)}:\n"
                + string.Join("\n", aDifferences.Take(20))
                + "\nAn ICU older than .NET's character data leaves the characters it does not know as they are, so check on a newer host before taking its rows."
                + " The rows this ICU gives:\n"
                + StrRows(aIcu));
        }
    }

    /// <summary>
    /// Each code point folds on its own: a mathematical capital, a fullwidth
    /// letter and a spacing diaeresis fold; a combining mark is not composed
    /// with the '&lt;' before it, where NFKC of the pair gives U+226E; a
    /// halfwidth katakana, whose fold holds no ASCII character, stays; and an
    /// unpaired surrogate and a letter whose fold is itself pass as they are.
    /// None of this needs ICU.
    /// </summary>
    [Fact]
    public void EachCodePointFoldsOnItsOwn()
    {
        Assert.Equal("Nu ̈x", CompatibilityFold.StrFold("\U0001D40Dｕ¨x"));
        Assert.Equal("≮", CompatibilityFold.StrFold("＜̸"));
        Assert.Equal("ｱ", CompatibilityFold.StrFold("ｱ"));
        Assert.Equal("a\uD800ä", CompatibilityFold.StrFold("a\uD800ä"));
    }

    /// <summary>
    /// The entries as CompatibilityFold.s_aFold writes them: a run of code
    /// points whose one-character folds are a run too becomes one row, and the
    /// rows are packed into lines of at most 120 columns, indented 8.
    /// </summary>
    private static string StrRows(List<(int nCodePoint, string strFold)> aEntries)
    {
        List<(int nFirst, int nLast, string strFold)> aRows = [];
        foreach ((int nCodePoint, string strFold) in aEntries)
        {
            if (aRows.Count > 0)
            {
                (int nFirst, int nLast, string strRowFold) = aRows[^1];
                if (nCodePoint == nLast + 1
                    && strFold.Length == 1
                    && strRowFold.Length == 1
                    && strFold[0] == (char)(strRowFold[0] + (nCodePoint - nFirst)))
                {
                    aRows[^1] = (nFirst, nCodePoint, strRowFold);
                    continue;
                }
            }

            aRows.Add((nCodePoint, nCodePoint, strFold));
        }

        List<string> aLines = [];
        StringBuilder oLine = new();
        foreach ((int nFirst, int nLast, string strFold) in aRows)
        {
            string strRow = $"(0x{nFirst:X4}, 0x{nLast:X4}, {StrLiteral(strFold)}),";
            if (oLine.Length > 0 && 8 + oLine.Length + 1 + strRow.Length > 120)
            {
                aLines.Add("        " + oLine);
                oLine.Clear();
            }

            if (oLine.Length > 0)
            {
                oLine.Append(' ');
            }

            oLine.Append(strRow);
        }

        aLines.Add("        " + oLine);
        return string.Join("\n", aLines);
    }

    private static string StrShown(string? strFold) => strFold is null ? "nothing" : StrLiteral(strFold);

    /// <summary>
    /// <paramref name="strText"/> as a C# string literal: printable ASCII as
    /// itself, '"' and '\' escaped, every other UTF-16 unit as \uXXXX.
    /// </summary>
    private static string StrLiteral(string strText)
    {
        StringBuilder oLiteral = new("\"");
        foreach (char c in strText)
        {
            if (c is '"' or '\\')
            {
                oLiteral.Append('\\').Append(c);
            }
            else if (c is >= ' ' and <= '~')
            {
                oLiteral.Append(c);
            }
            else
            {
                oLiteral.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
            }
        }

        return oLiteral.Append('"').ToString();
    }
}
