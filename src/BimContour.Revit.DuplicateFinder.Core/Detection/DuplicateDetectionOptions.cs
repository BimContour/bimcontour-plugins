using System;
using System.Collections.Generic;
using BimContour.Revit.DuplicateFinder.Core.Units;

namespace BimContour.Revit.DuplicateFinder.Core.Detection;

/// <summary>
///     The matching rules of one duplicate run: the geometry tolerance, the host filter and the
///     nested-component rule.
/// </summary>
public sealed class DuplicateDetectionOptions
{
    /// <summary>
    ///     The largest allowed deviation, in feet: applied per axis both to the centre offset and to
    ///     the size difference of the compared boxes. The default is 20 millimetres.
    /// </summary>
    public double Tolerance { get; set; } = UnitConverter.MillimetersToFeet(20);

    /// <summary>
    ///     When <see langword="true" />, a pair whose elements both report a host is only compared when
    ///     the hosts are the same. When a host is unknown, the geometry decides.
    /// </summary>
    public bool SameHostWallOnly { get; set; } = true;

    /// <summary>
    ///     When <see langword="true" />, a shared nested component and its parent are duplicates when
    ///     both carry the same non-empty classification code. The quantity schedule lists such a
    ///     component as a second record with the same code, so the volume is counted twice even when the
    ///     boxes differ (the parent usually has a frame around the leaf).
    /// </summary>
    public bool DetectNestedByCode { get; set; } = true;

    /// <summary>
    ///     When <see langword="true" />, a duplicate group prefers the member whose classification code is
    ///     filled as its primary element: among the readable ids the one with a non-empty code wins,
    ///     and only when all readable members have or lack the code the smallest readable id remains
    ///     primary. Nested groups still keep their parent. When <see langword="false" />, the primary is
    ///     always the smallest readable id (except for a nested group's parent).
    /// </summary>
    public bool PreferFilledCodeAsPrimary { get; set; } = true;

    /// <summary>
    ///     Classification codes that never make a nested pair a duplicate (compared case-insensitively,
    ///     after trim). Use it for placeholder codes such as «999» («не классифицировано») that are not
    ///     part of the quantity schedules. Affects the nested-code rule only: geometrically coincident
    ///     elements are still reported whatever their code.
    /// </summary>
    public IReadOnlyCollection<string> ExcludedCodes { get; set; } = Array.Empty<string>();
}
