using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Vatech.EzDent.Sdk.Dicom
{
    /// <summary>
    /// Patient and study tags extracted from a DICOM Part 10 file.
    /// </summary>
    public sealed class DicomPatientMetadata
    {
        /// <summary>
        /// DICOM tag (0010,0020) PatientID (typically mapped to PMS ChartNumber).
        /// </summary>
        public string? PatientId { get; set; }

        /// <summary>
        /// DICOM tag (0010,0010) PatientName.
        /// </summary>
        public string? PatientName { get; set; }

        /// <summary>
        /// DICOM tag (0010,0030) PatientBirthDate (raw YYYYMMDD).
        /// </summary>
        public string? PatientBirthDate { get; set; }

        /// <summary>
        /// DICOM tag (0008,0020) StudyDate (raw YYYYMMDD).
        /// </summary>
        public string? StudyDate { get; set; }
    }

    /// <summary>
    /// Lightweight, zero-dependency DICOM Part 10 header reader for extracting patient identification tags.
    /// </summary>
    public static class DicomMetadataReader
    {
        private const string ImplicitVrLittleEndianUid = "1.2.840.10008.1.2";

        private static readonly HashSet<string> FourByteLengthVrs = new HashSet<string>(StringComparer.Ordinal)
        {
            "OB", "OD", "OF", "OL", "OW", "SQ", "UC", "UN", "UR", "UT"
        };

        /// <summary>
        /// Attempts to read patient identification metadata from a <c>.dcm</c> file on disk.
        /// Returns <c>false</c> if the file is not a valid DICOM Part 10 file or cannot be read.
        /// </summary>
        public static bool TryRead(string filePath, out DicomPatientMetadata? metadata)
        {
            metadata = null;
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return false;
            }

            try
            {
                using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    return TryRead(stream, out metadata);
                }
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Attempts to read patient identification metadata from a seekable DICOM Part 10 stream.
        /// </summary>
        public static bool TryRead(Stream stream, out DicomPatientMetadata? metadata)
        {
            metadata = null;
            if (stream == null || !stream.CanRead || stream.Length < 132)
            {
                return false;
            }

            try
            {
                using (var reader = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true))
                {
                    stream.Seek(128, SeekOrigin.Begin);
                    var magic = reader.ReadBytes(4);
                    if (magic.Length != 4 || magic[0] != 'D' || magic[1] != 'I' || magic[2] != 'C' || magic[3] != 'M')
                    {
                        return false;
                    }

                    var result = new DicomPatientMetadata();
                    bool explicitVrAfterMeta = true;
                    Encoding textEncoding = Encoding.UTF8;

                    while (stream.Position + 8 <= stream.Length)
                    {
                        ushort group = reader.ReadUInt16();
                        ushort element = reader.ReadUInt16();

                        // Stop once we pass the patient group (0010) or hit pixel data (7FE0).
                        if (group > 0x0010)
                        {
                            break;
                        }

                        bool isMetaGroup = group == 0x0002;
                        bool useExplicitVr = isMetaGroup || explicitVrAfterMeta;

                        string? vr = null;
                        uint length;

                        if (useExplicitVr)
                        {
                            var vrBytes = reader.ReadBytes(2);
                            if (vrBytes.Length < 2)
                            {
                                break;
                            }

                            vr = Encoding.ASCII.GetString(vrBytes);
                            if (FourByteLengthVrs.Contains(vr))
                            {
                                if (stream.Position + 6 > stream.Length)
                                {
                                    break;
                                }

                                reader.ReadUInt16(); // reserved
                                length = reader.ReadUInt32();
                            }
                            else
                            {
                                length = reader.ReadUInt16();
                            }
                        }
                        else
                        {
                            length = reader.ReadUInt32();
                        }

                        // Undefined length (0xFFFFFFFF) — only encountered in sequences/encapsulated items; stop safely.
                        if (length == 0xFFFFFFFF)
                        {
                            break;
                        }

                        if (length > stream.Length - stream.Position)
                        {
                            break;
                        }

                        bool needsValue =
                            (group == 0x0002 && element == 0x0010) ||
                            (group == 0x0008 && (element == 0x0005 || element == 0x0020)) ||
                            (group == 0x0010 && (element == 0x0010 || element == 0x0020 || element == 0x0030));

                        if (!needsValue)
                        {
                            stream.Seek(length, SeekOrigin.Current);
                            continue;
                        }

                        var valueBytes = reader.ReadBytes((int)length);
                        if (group == 0x0002 && element == 0x0010)
                        {
                            var transferSyntax = Encoding.ASCII.GetString(valueBytes).Trim('\0', ' ');
                            explicitVrAfterMeta = !string.Equals(transferSyntax, ImplicitVrLittleEndianUid, StringComparison.Ordinal);
                        }
                        else if (group == 0x0008 && element == 0x0005)
                        {
                            var charset = Encoding.ASCII.GetString(valueBytes).Trim('\0', ' ');
                            if (charset.IndexOf("ISO_IR 100", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                textEncoding = Encoding.GetEncoding("ISO-8859-1");
                            }
                        }
                        else if (group == 0x0008 && element == 0x0020)
                        {
                            result.StudyDate = TrimDicomText(textEncoding, valueBytes);
                        }
                        else if (group == 0x0010 && element == 0x0010)
                        {
                            result.PatientName = TrimDicomText(textEncoding, valueBytes);
                        }
                        else if (group == 0x0010 && element == 0x0020)
                        {
                            result.PatientId = TrimDicomText(textEncoding, valueBytes);
                        }
                        else if (group == 0x0010 && element == 0x0030)
                        {
                            result.PatientBirthDate = TrimDicomText(textEncoding, valueBytes);
                        }
                    }

                    metadata = result;
                    return !string.IsNullOrWhiteSpace(result.PatientId) ||
                           !string.IsNullOrWhiteSpace(result.PatientName) ||
                           !string.IsNullOrWhiteSpace(result.StudyDate);
                }
            }
            catch
            {
                return false;
            }
        }

        private static string? TrimDicomText(Encoding encoding, byte[] bytes)
        {
            var text = encoding.GetString(bytes).Trim('\0', ' ', '\r', '\n');
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }
}
