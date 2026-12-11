using System;
using System.Collections.Generic;
using System.Globalization;
using Isidore.Maths;
using System.Linq;
using Isidore.Render;

namespace Isidore.Load
{
    /// <summary>
    /// A toolbox for loading Wavefront Object as a polymesh
    /// </summary>
    public class OBJ
    {
        /// <summary>
        /// Loads a Wavefront Object as a polymesh
        /// </summary>
        /// <param name="fileName"> File name of object file 
        /// to load </param>
        /// <returns> Polymesh </returns>
        public static Polyshape Load(string fileName)
        {
            string[] text = Text.Load(fileName);
            return Read(text);
        }

        /// <summary>
        /// Reads Wavefront Object data contained as an array of strings
        /// and returns a polymesh
        /// </summary>
        /// <param name="lines"> String array containing the 
        /// Object data </param>
        /// <returns> Polymesh </returns>
        public static Polyshape Read(string[] lines)
        {
            var meshes = new Polyshape();
            var positions = new List<double[]>();
            var normals = new List<double[]>();
            var texCoords = new List<double[]>();
            var indices = new Dictionary<(int, int, int), int>();
            var vertices = new Vertices();
            var faces = new List<int[]>();
            string name = null;

            void FinishMesh()
            {
                if (faces.Count == 0) return;
                meshes.Add(new Mesh(faces, vertices) { Name = name });
                vertices = new Vertices();
                faces = new List<int[]>();
                indices.Clear();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Split('#')[0].Trim();
                while (line.EndsWith("\\", StringComparison.Ordinal) && i + 1 < lines.Length)
                    line = line.Substring(0, line.Length - 1) + " " + lines[++i].Split('#')[0].Trim();

                string[] fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0) continue;
                switch (fields[0])
                {
                    case "o":
                    case "g":
                        FinishMesh();
                        name = string.Join(" ", fields.Skip(1));
                        break;
                    case "v":
                    case "vn":
                    case "vt":
                        var table = fields[0] == "v" ? positions : fields[0] == "vn" ? normals : texCoords;
                        table.Add(fields.Skip(1).Select(token => double.Parse(token,
                            NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray());
                        break;
                    case "f":
                        var polygon = new List<int>();
                        foreach (string token in fields.Skip(1))
                        {
                            string[] parts = token.Split('/');
                            if (parts.Length > 3)
                                throw new FormatException("Invalid OBJ face corner: " + token);
                            int p = ResolveIndex(parts[0], positions.Count);
                            int t = parts.Length > 1 && parts[1].Length > 0
                                ? ResolveIndex(parts[1], texCoords.Count) : -1;
                            int n = parts.Length > 2 && parts[2].Length > 0
                                ? ResolveIndex(parts[2], normals.Count) : -1;
                            var key = (p, t, n);
                            if (!indices.TryGetValue(key, out int index))
                            {
                                index = vertices.Count;
                                vertices.Add(new Vertex(new Point((double[])positions[p].Clone()),
                                    n < 0 ? null : new Normal((double[])normals[n].Clone()),
                                    t < 0 ? null : (double[])texCoords[t].Clone()));
                                indices.Add(key, index);
                            }
                            polygon.Add(index);
                        }
                        Triangulate(polygon, vertices, faces);
                        break;
                }
            }
            FinishMesh();
            return meshes;
        }

        private static int ResolveIndex(string token, int count)
        {
            int index = int.Parse(token, CultureInfo.InvariantCulture);
            int offset = index < 0 ? count + index : index - 1;
            if (offset < 0 || offset >= count)
                throw new FormatException("OBJ index outside its attribute table: " + token);
            return offset;
        }

        private static void Triangulate(List<int> corners, Vertices vertices, List<int[]> faces)
        {
            if (corners.Count < 3)
                throw new FormatException("An OBJ face requires at least three corners.");
            if (corners.Count > 3)
            {
                // Project onto the coordinate plane with the largest signed area.
                double[] area = new double[3];
                for (int i = 0; i < corners.Count; i++)
                {
                    var a = vertices[corners[i]].Position.Comp;
                    var b = vertices[corners[(i + 1) % corners.Count]].Position.Comp;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        int x = (axis + 1) % 3, y = (axis + 2) % 3;
                        area[axis] += a[x] * b[y] - a[y] * b[x];
                    }
                }
                int normalAxis = 0;
                for (int axis = 1; axis < 3; axis++)
                    if (Math.Abs(area[axis]) > Math.Abs(area[normalAxis])) normalAxis = axis;
                int u = (normalAxis + 1) % 3, v = (normalAxis + 2) % 3;
                int winding = Math.Sign(area[normalAxis]);
                double Turn(int first, int second, int third)
                {
                    var a = vertices[first].Position.Comp;
                    var b = vertices[second].Position.Comp;
                    var c = vertices[third].Position.Comp;
                    return winding * ((b[u]-a[u]) * (c[v]-a[v]) - (b[v]-a[v]) * (c[u]-a[u]));
                }

                while (corners.Count > 3)
                {
                    int ear = -1;
                    for (int i = 0; i < corners.Count; i++)
                    {
                        int a = corners[(i + corners.Count - 1) % corners.Count];
                        int b = corners[i], c = corners[(i + 1) % corners.Count];
                        if (Turn(a, b, c) <= 0) continue;
                        if (corners.Any(p => p != a && p != b && p != c &&
                            Turn(a, b, p) >= 0 && Turn(b, c, p) >= 0 && Turn(c, a, p) >= 0))
                            continue;
                        faces.Add(new[] { a, b, c });
                        ear = i;
                        break;
                    }
                    if (ear < 0)
                        throw new FormatException("Cannot triangulate a degenerate or non-simple OBJ face.");
                    corners.RemoveAt(ear);
                }
            }
            faces.Add(corners.ToArray());
        }
    }
}
