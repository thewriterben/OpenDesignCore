using System.Globalization;

namespace OpenDesignCore;

/// <summary>
/// Reads a command's number options from the command line, all by one rule:
/// digits with a decimal point, the invariant culture, no thousands mark, and
/// a finite result. <see cref="VoxelOption"/> reads <c>--voxel-mm</c> by the
/// same rule and adds its own (ADR-0003).
/// </summary>
/// <remarks>
/// <para>
/// Until 2026-12-20 each command parsed its own numbers, with
/// <c>float.Parse(s, InvariantCulture)</c> or <c>float.TryParse</c>. With no
/// <see cref="NumberStyles"/> those calls allow a thousands mark, which in
/// the invariant culture is a comma, and they do not check where the mark
/// falls: <c>--margin-mm 2,5</c> was read as 25 mm, built a 75.40 mm plate,
/// recorded "25.000" in provenance and exited 0 (measured at
/// <c>937630cf</c>). Where a command called <c>Parse</c>, text that is not a
/// number threw an unhandled <see cref="FormatException"/>. <c>NaN</c> and
/// <c>Infinity</c> parsed and were taken as values.
/// </para>
/// <para>
/// A read never throws. A value that is not a number is kept as a refusal and
/// the read returns NaN (zero for a whole number, false for a switch), which
/// is not a value to use: the command calls <see cref="BRefused"/> once after
/// its reads and stops with exit code 2 when it returns true. Range checks
/// (above zero and the like) stay in the models, which already make them.
/// </para>
/// </remarks>
internal sealed class NumberOptions(IReadOnlyDictionary<string, string> oOpts)
{
    private readonly List<string> _aRefusals = [];

    /// <summary>
    /// The one parse rule for a decimal number on the command line. A comma is
    /// refused. NaN and the infinities parse: the caller checks for a finite
    /// value, so that it can say which of the two went wrong.
    /// </summary>
    public static bool BTryParse(string strValue, out float fValue)
        => float.TryParse(strValue, NumberStyles.Float, CultureInfo.InvariantCulture, out fValue);

    /// <inheritdoc cref="BTryParse(string, out float)"/>
    public static bool BTryParse(string strValue, out double fValue)
        => double.TryParse(strValue, NumberStyles.Float, CultureInfo.InvariantCulture, out fValue);

    /// <summary>An optional number with no default: null when the option is not given.</summary>
    public float? FSingle(string strName)
    {
        if (!oOpts.TryGetValue(strName, out string? strValue))
            return null;
        if (!BTryParse(strValue, out float fValue))
            return FRefuse(StrNotANumber(strName, strValue));
        return float.IsFinite(fValue) ? fValue : FRefuse(StrNotFinite(strName, strValue));
    }

    /// <summary>An optional number: the default when the option is not given.</summary>
    public float FSingleOr(string strName, float fDefault)
        => FSingle(strName) ?? fDefault;

    /// <summary>
    /// A number with no default. When the option is not given,
    /// <paramref name="strWhenMissing"/> is the refusal, word for word.
    /// </summary>
    public float FSingleRequired(string strName, string strWhenMissing)
        => FSingle(strName) ?? FRefuse(strWhenMissing);

    /// <inheritdoc cref="FSingle"/>
    public double? FDouble(string strName)
    {
        if (!oOpts.TryGetValue(strName, out string? strValue))
            return null;
        if (!BTryParse(strValue, out double fValue))
            return FRefuse(StrNotANumber(strName, strValue));
        return double.IsFinite(fValue) ? fValue : FRefuse(StrNotFinite(strName, strValue));
    }

    /// <inheritdoc cref="FSingleRequired"/>
    public double FDoubleRequired(string strName, string strWhenMissing)
        => FDouble(strName) ?? FRefuse(strWhenMissing);

    /// <summary>An optional whole number: the default when the option is not given.</summary>
    public int NInt32Or(string strName, int nDefault)
    {
        if (!oOpts.TryGetValue(strName, out string? strValue))
            return nDefault;
        if (int.TryParse(strValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int nValue))
            return nValue;
        _aRefusals.Add(StrNotWhole(strName, strValue));
        return 0;
    }

    /// <summary>
    /// A whole number with no default. When the option is not given,
    /// <paramref name="strWhenMissing"/> is the refusal, word for word.
    /// </summary>
    public long NInt64Required(string strName, string strWhenMissing)
    {
        if (!oOpts.TryGetValue(strName, out string? strValue))
        {
            _aRefusals.Add(strWhenMissing);
            return 0;
        }
        if (long.TryParse(strValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out long nValue))
            return nValue;
        _aRefusals.Add(StrNotWhole(strName, strValue));
        return 0;
    }

    /// <summary>
    /// An optional switch that takes <c>true</c> or <c>false</c>: null when
    /// the option is not given. It is read here, though it is not a number,
    /// because <c>bool.Parse</c> threw the same unhandled exception on any
    /// other text.
    /// </summary>
    public bool? BSwitch(string strName)
    {
        if (!oOpts.TryGetValue(strName, out string? strValue))
            return null;
        if (bool.TryParse(strValue, out bool bValue))
            return bValue;
        _aRefusals.Add($"--{strName} '{strValue}' is not true or false.");
        return false;
    }

    /// <summary>
    /// True when any read was refused, after writing one line for each to
    /// <paramref name="oError"/>. The values read are then not to be used.
    /// </summary>
    public bool BRefused(TextWriter oError)
    {
        foreach (string strRefusal in _aRefusals)
            oError.WriteLine(strRefusal);
        return _aRefusals.Count > 0;
    }

    private float FRefuse(string strRefusal)
    {
        _aRefusals.Add(strRefusal);
        return float.NaN;
    }

    private static string StrNotANumber(string strName, string strValue)
        => $"--{strName} '{strValue}' is not a number. Write it with a decimal point and no unit, such as 2.5.";

    private static string StrNotFinite(string strName, string strValue)
        => $"--{strName} {strValue} is not a finite number.";

    private static string StrNotWhole(string strName, string strValue)
        => $"--{strName} '{strValue}' is not a whole number.";
}
