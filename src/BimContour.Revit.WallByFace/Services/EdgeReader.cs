using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;
using BimContour.Revit.WallByFace.Core.Targets;

namespace BimContour.Revit.WallByFace.Services;

/// <summary>
///     Reads the edges of an element's solids — the geometry a hosted profile is created from — as plain
///     snapshots plus the Revit <see cref="Reference" /> the sweep is created with. The solid geometry is
///     read on the Revit thread right before the element's transaction: a <c>Solid</c>, an <c>Edge</c> and
///     its <c>Reference</c> are invalidated by the next document regeneration, so nothing but the plain
///     signature and the length may outlive the read.
/// </summary>
internal static class EdgeReader
{
    /// <summary>One metre in feet: Revit geometry is in feet, the core edge rule works in metres.</summary>
    public const double FeetToMeters = 0.3048;

    /// <summary>How long a curve may be and still count as a degenerate edge, in feet.</summary>
    private const double MinimumLengthFeet = 1e-6;

    /// <summary>The signature grid in feet: 1 mm. Two corners within the grid quantize to the same key.</summary>
    private const double SignatureGridFeet = 1.0 / 304.8;

    /// <summary>
    ///     Reads the edges of the element's solid bodies: the edges with a computed <see cref="Reference" />,
    ///     without degenerate curves and without duplicates — a multi-solid element may report the same
    ///     geometric edge from two bodies, and a duplicate would become a second profile segment.
    /// </summary>
    /// <param name="element">The element whose geometry is read; it must be in the current document.</param>
    public static IReadOnlyList<ElementEdge> ReadEdges(Element element)
    {
        var edges = new List<ElementEdge>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var solid in SolidReader.ReadElementSolids(element))
        {
            foreach (Edge edge in solid.Edges)
            {
                var reference = edge.Reference;
                if (reference is null) continue;

                Curve? curve;
                try
                {
                    curve = edge.AsCurve();
                }
                catch (Autodesk.Revit.Exceptions.ApplicationException)
                {
                    // An edge whose curve cannot be read is not worth failing the element over.
                    continue;
                }

                if (curve is null) continue;

                var length = curve.Length;
                if (double.IsNaN(length) || length <= MinimumLengthFeet) continue;

                var start = curve.GetEndPoint(0);
                var end = curve.GetEndPoint(1);
                var signature = SignatureOf(start, end);
                if (!seen.Add(signature)) continue;

                ReadZRange(curve, out var minZ, out var maxZ);
                edges.Add(new ElementEdge(reference, start, end, curve is Arc, length, minZ, maxZ));
            }
        }

        return edges;
    }

    /// <summary>
    ///     The canonical key of an edge: its endpoints quantized to a 1 mm grid and ordered so the two
    ///     directions of one edge give the same key. The key matches an edge between two geometry reads
    ///     — the <see cref="Edge" /> and its <see cref="Reference" /> are invalidated by the document
    ///     regeneration of the profile created before it.
    /// </summary>
    /// <param name="start">One endpoint of the edge.</param>
    /// <param name="end">The other endpoint of the edge.</param>
    public static string SignatureOf(XYZ start, XYZ end)
    {
        var first = Quantize(start);
        var second = Quantize(end);

        return string.CompareOrdinal(first, second) <= 0
            ? first + "|" + second
            : second + "|" + first;
    }

    /// <summary>Quantizes a point to the signature grid.</summary>
    private static string Quantize(XYZ point) =>
        Quantize(point.X) + "," + Quantize(point.Y) + "," + Quantize(point.Z);

    /// <summary>Quantizes a coordinate to the signature grid.</summary>
    private static long Quantize(double value) =>
        (long)Math.Round(value / SignatureGridFeet, MidpointRounding.AwayFromZero);

    /// <summary>
    ///     Reads the world Z range of a curve from its tessellation: the lowest point of an arc may sit
    ///     between its endpoints, not only on them.
    /// </summary>
    private static void ReadZRange(Curve curve, out double minZ, out double maxZ)
    {
        minZ = double.MaxValue;
        maxZ = double.MinValue;

        foreach (var point in curve.Tessellate())
        {
            minZ = Math.Min(minZ, point.Z);
            maxZ = Math.Max(maxZ, point.Z);
        }

        if (minZ <= maxZ) return;

        var start = curve.GetEndPoint(0);
        var end = curve.GetEndPoint(1);
        minZ = Math.Min(start.Z, end.Z);
        maxZ = Math.Max(start.Z, end.Z);
    }
}

/// <summary>
///     One solid edge the profile engine works with: the Revit <see cref="Reference" /> the hosted sweep
///     is created from, the endpoints in feet and the plain values that survive the document
///     regeneration. A <c>Reference</c> is applied only within the read it came from and is re-read for
///     every creation; the <see cref="Signature" /> is how a re-read edge is matched back to a selected
///     one.
/// </summary>
internal sealed class ElementEdge
{
    /// <summary>Creates the snapshot.</summary>
    /// <param name="reference">The edge reference a hosted sweep is created from.</param>
    /// <param name="start">The start point of the edge, in feet.</param>
    /// <param name="end">The end point of the edge, in feet.</param>
    /// <param name="isArc">Whether the edge is an arc rather than a line.</param>
    /// <param name="lengthFeet">The edge length, in feet.</param>
    /// <param name="minZFeet">The lowest point of the edge, in feet.</param>
    /// <param name="maxZFeet">The highest point of the edge, in feet.</param>
    public ElementEdge(Reference reference, XYZ start, XYZ end, bool isArc, double lengthFeet, double minZFeet, double maxZFeet)
    {
        Reference = reference;
        Start = start;
        End = end;
        IsArc = isArc;
        LengthFeet = lengthFeet;
        MinZFeet = minZFeet;
        MaxZFeet = maxZFeet;
        Signature = EdgeReader.SignatureOf(start, end);
    }

    /// <summary>The edge reference a hosted sweep is created from.</summary>
    public Reference Reference { get; }

    /// <summary>The start point of the edge, in feet.</summary>
    public XYZ Start { get; }

    /// <summary>The end point of the edge, in feet.</summary>
    public XYZ End { get; }

    /// <summary>Whether the edge is an arc rather than a line.</summary>
    public bool IsArc { get; }

    /// <summary>The edge length, in feet.</summary>
    public double LengthFeet { get; }

    /// <summary>The lowest point of the edge, in feet.</summary>
    public double MinZFeet { get; }

    /// <summary>The highest point of the edge, in feet.</summary>
    public double MaxZFeet { get; }

    /// <summary>The canonical edge key within the 1 mm grid, equal across geometry reads of the same edge.</summary>
    public string Signature { get; }

    /// <summary>The edge length in metres, the unit the row total is reported in.</summary>
    public double LengthMeters => LengthFeet * EdgeReader.FeetToMeters;

    /// <summary>Snapshots the edge for the core rule: the length and the endpoints in metres.</summary>
    public EdgeCandidate ToCandidate() => new(
        LengthMeters,
        Start.X * EdgeReader.FeetToMeters,
        Start.Y * EdgeReader.FeetToMeters,
        Start.Z * EdgeReader.FeetToMeters,
        End.X * EdgeReader.FeetToMeters,
        End.Y * EdgeReader.FeetToMeters,
        End.Z * EdgeReader.FeetToMeters);
}
