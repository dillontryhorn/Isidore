using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text.RegularExpressions; // For using Regex

namespace Isidore.Load
{

    /// <summary>
    /// Provides means for passing data
    /// </summary>
    public partial class Data
    {
        /// <summary>
        /// Structure for storing Tecplot 3D data
        /// </summary>
        public struct Tecplot
        {
            /// <summary>
            /// Plot title
            /// </summary>
            public string Title;

            /// <summary>
            /// Variables names
            /// </summary>
            public string[] Variables;

            /// <summary>
            /// Ant auxiliary data included in the file header
            /// </summary>
            public string[] AuxiliaryData;

            /// <summary>
            /// 3D data contained in the file
            /// </summary>
            public double[][, ,] Data;
        }
    }

    /// <summary>
    /// A toolbox for loading data from files into memory
    /// </summary>
    public partial class Load
    {
        // Older callers can read a header, then request the data separately.
        // Remember only the path; each operation owns and closes its reader.
        [ThreadStatic]
        private static string lastTecplotFile;
        private static readonly Regex Quoted = new Regex("\"([^\"]*)\"");
        private static readonly Regex Dimension = new Regex(@"\b([IJK])\s*=\s*(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Packing = new Regex(@"\b(?:DATAPACKING|F)\s*=\s*(BLOCK|POINT)\b",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>Loads an ordered ASCII Tecplot zone.</summary>
        public static Data.Tecplot Tecplot(string fileStr)
        {
            using (var reader = File.OpenText(fileStr))
            {
                var header = ReadHeader(reader, out string firstLine);
                var data = ReadData(reader, firstLine, header.Item4, header.Item2.Count, header.Item5);
                lastTecplotFile = Path.GetFullPath(fileStr);
                return new Data.Tecplot
                {
                    Title = header.Item1,
                    Variables = header.Item2.ToArray(),
                    AuxiliaryData = header.Item3.ToArray(),
                    Data = data
                };
            }
        }

        /// <summary>Reads the header of the most recently selected file on this thread.</summary>
        public static Tuple<string, List<string>, List<string>, int[], bool> TecplotHeader()
        {
            return TecplotHeader(SelectedFile());
        }

        /// <summary>Reads the zone metadata without keeping the input file open.</summary>
        public static Tuple<string, List<string>, List<string>, int[], bool> TecplotHeader(string fileStr)
        {
            using (var reader = File.OpenText(fileStr))
            {
                var header = ReadHeader(reader, out _);
                lastTecplotFile = Path.GetFullPath(fileStr);
                return header;
            }
        }

        private static string SelectedFile()
        {
            return lastTecplotFile ?? throw new InvalidOperationException("Select a Tecplot file first.");
        }

        /// <summary>Reads block-packed data from the selected file.</summary>
        public static double[][,,] assembleTecplotBlock(int[] dimSize, int valNum)
        {
            return ReadSelectedData(dimSize, valNum, true);
        }

        /// <summary>Reads point-packed data from the selected file.</summary>
        public static double[][,,] assembleTecplotPoint(int[] dimSize, int valNum)
        {
            return ReadSelectedData(dimSize, valNum, false);
        }

        private static double[][,,] ReadSelectedData(int[] dimensions, int variables, bool block)
        {
            using (var reader = File.OpenText(SelectedFile()))
            {
                ReadHeader(reader, out string firstLine);
                return ReadData(reader, firstLine, dimensions, variables, block);
            }
        }

        private static Tuple<string, List<string>, List<string>, int[], bool> ReadHeader(
            TextReader reader, out string firstLine)
        {
            string title = null;
            var variables = new List<string>();
            var auxiliary = new List<string>();
            var dimensions = new[] { 1, 1, 1 };
            bool block = false, zone = false, readingVariables = false;
            firstLine = null;
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                line = line.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                if (line.StartsWith("TITLE", StringComparison.OrdinalIgnoreCase))
                    title = Quoted.Match(line).Groups[1].Value;
                else if (line.StartsWith("VARIABLES", StringComparison.OrdinalIgnoreCase) ||
                    (readingVariables && line.StartsWith("\"")))
                {
                    readingVariables = true;
                    foreach (Match match in Quoted.Matches(line))
                        variables.Add(match.Groups[1].Value);
                }
                else if (line.IndexOf("AUXDATA", StringComparison.OrdinalIgnoreCase) >= 0)
                    auxiliary.Add(line.Substring(line.IndexOf("AUXDATA", StringComparison.OrdinalIgnoreCase) + 7).Trim());
                else
                {
                    readingVariables = false;
                    if (line.StartsWith("ZONE", StringComparison.OrdinalIgnoreCase)) zone = true;
                    if (!zone) continue;

                    char first = line[0];
                    if (char.IsDigit(first) || first == '-' || first == '+' || first == '.' ||
                        line.StartsWith("NaN", StringComparison.OrdinalIgnoreCase) ||
                        line.StartsWith("Infinity", StringComparison.OrdinalIgnoreCase))
                    {
                        firstLine = line;
                        break;
                    }
                    foreach (Match match in Dimension.Matches(line))
                    {
                        int axis = char.ToUpperInvariant(match.Groups[1].Value[0]) - 'I';
                        dimensions[axis] = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                    }
                    Match packing = Packing.Match(line);
                    if (packing.Success)
                        block = packing.Groups[1].Value.Equals("BLOCK", StringComparison.OrdinalIgnoreCase);
                }
            }
            return Tuple.Create(title, variables, auxiliary, dimensions, block);
        }

        private static double[][,,] ReadData(TextReader reader, string line, int[] size, int variables, bool block)
        {
            if (!block) throw new NotImplementedException();
            int points = checked(size[0] * size[1] * size[2]);
            int total = checked(points * variables);
            var data = new double[variables][,,];
            for (int v = 0; v < variables; v++)
                data[v] = new double[size[0], size[1], size[2]];

            int count = 0;
            while (line != null)
            {
                string record = line.Split('#')[0];
                foreach (string token in record.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (count >= total) throw new FormatException("More values than declared for this Tecplot zone.");
                    int point = count % points;
                    int variable = count / points;
                    data[variable][point % size[0], point / size[0] % size[1], point / size[0] / size[1]] =
                        double.Parse(token, NumberStyles.Float, CultureInfo.InvariantCulture);
                    count++;
                }
                line = reader.ReadLine();
            }
            if (count != total) throw new EndOfStreamException("Incomplete Tecplot zone data.");
            return data;
        }
    }
}
