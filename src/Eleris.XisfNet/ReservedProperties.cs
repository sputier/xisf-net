namespace Eleris.XisfNet;

/// <summary>
/// The property identifiers that XISF 1.0 reserves, with their types: the metadata properties of section 11.4 and the astronomical
/// image properties of sections 11.5.3.1 to 11.5.3.6, and the astrometric solution properties of section 11.5.3.7. They "must not be used for purposes different from the ones described": a property
/// created by the program with one of these identifiers gets its type. Properties read from a file are kept as they were written.
/// </summary>
internal static class ReservedProperties
{
    private static readonly Dictionary<string, XisfPropertyType> Types = Build();

    /// <summary>The type the specification gives an identifier, or null when it reserves none.</summary>
    public static XisfPropertyType? TypeOf(string id) => Types.TryGetValue(id, out var type) ? type : null;

    private static Dictionary<string, XisfPropertyType> Build()
    {
        const XisfPropertyType S = XisfPropertyType.String, T = XisfPropertyType.TimePoint, F32 = XisfPropertyType.Float32,
            F64 = XisfPropertyType.Float64, I32 = XisfPropertyType.Int32, U16 = XisfPropertyType.UInt16, U32 = XisfPropertyType.UInt32;
        var types = new Dictionary<string, XisfPropertyType>(StringComparer.Ordinal);
        void Add(string prefix, XisfPropertyType type, params string[] names)
        {
            foreach (string name in names) types.Add(prefix + name, type);
        }

        // Section 11.4: metadata.
        Add("XISF:", T, "CreationTime", "OriginalCreationTime");
        Add("XISF:", U16, "BlockAlignmentSize", "MaxInlineBlockSize");
        Add("XISF:", I32, "CompressionLevel");
        Add("XISF:", S, "CreatorApplication", "Abstract", "AccessRights", "Authors", "BibliographicReferences", "BriefDescription",
            "ChecksumAlgorithms", "CompressionCodecs", "Contributors", "Copyright", "CreatorModule", "CreatorOS", "Description", "Keywords",
            "Languages", "License", "OutputHints", "RelatedResources", "Title");

        // Sections 11.5.3.1 and 11.5.3.2: observer and organization.
        Add("Observer:", S, "EmailAddress", "Name", "PostalAddress", "Website");
        Add("Organization:", S, "EmailAddress", "Name", "PostalAddress", "Website");

        // Section 11.5.3.3: observation.
        Add("Observation:", S, "BibliographicReferences", "CelestialReferenceSystem", "Description", "GeodeticReferenceSystem", "Location:Name",
            "Object:Name", "RelatedResources", "Title");
        Add("Observation:", F64, "Center:Dec", "Center:RA", "Center:X", "Center:Y", "Equinox", "Location:Elevation", "Location:Latitude",
            "Location:Longitude", "Object:Dec", "Object:RA");
        Add("Observation:", F32, "Meteorology:AmbientTemperature", "Meteorology:AtmosphericPressure", "Meteorology:RelativeHumidity",
            "Meteorology:WindDirection", "Meteorology:WindGust", "Meteorology:WindSpeed");
        Add("Observation:", T, "Time:End", "Time:Start");

        // Section 11.5.3.4: instrument.
        Add("Instrument:", F32, "Camera:Gain", "Camera:ReadoutNoise", "Camera:Rotation", "ExposureTime", "Focuser:Position",
            "Sensor:TargetTemperature", "Sensor:Temperature", "Sensor:XPixelSize", "Sensor:YPixelSize", "Telescope:Aperture",
            "Telescope:CollectingArea", "Telescope:FocalLength");
        Add("Instrument:", I32, "Camera:ISOSpeed", "Camera:XBinning", "Camera:YBinning");
        Add("Instrument:", S, "Camera:Name", "Filter:Name", "Telescope:Name");

        // Sections 11.5.3.5 and 11.5.3.6: image and processing.
        Add("Image:", U32, "FrameNumber");
        Add("Image:", S, "GroupId", "SubgroupId");
        Add("Processing:", S, "Description", "History");

        // Section 11.5.3.7: astrometric solutions, layer by layer.
        const XisfPropertyType V = XisfPropertyType.F64Vector, M = XisfPropertyType.F64Matrix, IV = XisfPropertyType.I32Vector;
        const string A = "AstrometricSolution:";
        Add(A, S, "Version", "ProjectionSystem", "CelestialReferenceSystem", "Catalog", "CreatorApplication", "CreatorModule", "CreatorOS");
        Add(A, V, "ReferenceCelestialCoordinates", "ReferenceImageCoordinates", "ReferenceNativeCoordinates", "CelestialPoleNativeCoordinates",
            "Weights");
        Add(A, M, "LinearTransformationMatrix", "ProjectiveTransformation:ImageToProjection", "ProjectiveTransformation:ProjectionToImage",
            "ControlPoints:Celestial", "ControlPoints:Image");
        Add(A, IV, "ControlPoints:Rejected");
        Add(A, T, "CreationTime");
        foreach (string direction in new[] { "ImageToProjection:", "ProjectionToImage:" })
        {
            string d = A + "DistortionModel:" + direction;
            Add(d, S, "BasisFunction", "Terms");
            Add(d, I32, "Order");
            Add(d, XisfPropertyType.Boolean, "Polynomial");
            Add(d, F64, "Global:X:ShapeParameter", "Global:Y:ShapeParameter", "Fallback:X:ShapeParameter", "Fallback:Y:ShapeParameter",
                "Fallback:Threshold");
            Add(d, V, "Local:Radius", "Local:X:ShapeParameter", "Local:Y:ShapeParameter");
            Add(d, IV, "Local:X:NodeOffsets", "Local:Y:NodeOffsets");
            Add(d, M, "Local:Center", "Local:X:Normalization", "Local:Y:Normalization", "Local:X:Nodes", "Local:Y:Nodes");
            foreach (string term in new[] { "Global:", "Fallback:" })
            {
                foreach (string axis in new[] { "X:", "Y:" })
                {
                    Add(d + term + axis, V, "Normalization", "Coefficients");
                    Add(d + term + axis, M, "Nodes");
                }
            }
            Add(d, V, "Local:X:Coefficients", "Local:Y:Coefficients");
        }
        return types;
    }
}
