using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace LFModManager.Core
{
    /// <summary>
    /// Reads attributes made of plain strings, such as [BepInPlugin("id", "name", "1.0")], straight from the bytes of a
    /// .NET dll (ECMA-335, II.24). The dll is never loaded, so none of its code can run. Throws if the dll as a whole is damaged.
    /// </summary>
    public static class DllReader
    {
        const int MaxFound = 100, MaxText = 1000; // far more than any real plugin; keeps a hostile dll from using up memory

        /// <param name="damaged">How many such attributes could not be read; the others are still returned.</param>
        public static List<string[]> StringAttributes(byte[] dll, string nameSpace, string attribute, int count, out int damaged)
        {
            damaged = 0;
            var result = new List<string[]>();
            int U16(int o) => BitConverter.ToUInt16(dll, o);
            int I32(int o) => BitConverter.ToInt32(dll, o);

            // PE header -> CLI header -> metadata
            int pe = I32(0x3c);
            if (U16(0) != 0x5a4d || I32(pe) != 0x4550) return result;
            int sections = U16(pe + 6), optional = pe + 24, table = optional + U16(pe + 20);
            int directories = optional + (U16(optional) == 0x20b ? 112 : 96);
            int Offset(int rva)
            {
                for (int i = 0; i < sections; i++)
                {
                    int s = table + 40 * i, start = I32(s + 12);
                    if (rva >= start && rva < start + Math.Max(I32(s + 8), I32(s + 16))) return rva - start + I32(s + 20);
                }
                throw new InvalidDataException();
            }
            int cliRva = I32(directories + 14 * 8);
            if (cliRva == 0) return result; // a native dll
            int meta = Offset(I32(Offset(cliRva) + 8));
            if (I32(meta) != 0x424a5342) throw new InvalidDataException();
            int pos = meta + 16 + I32(meta + 12);
            int streams = U16(pos + 2);
            pos += 4;
            int tables = -1, strings = -1, blobs = -1;
            for (int i = 0; i < streams; i++)
            {
                int start = meta + I32(pos), end = Array.IndexOf(dll, (byte)0, pos + 8);
                var name = Encoding.ASCII.GetString(dll, pos + 8, end - pos - 8);
                if (name == "#-") throw new InvalidDataException(); // edit-and-continue tables: no compiler writes them into a release
                if (name == "#~") tables = start; else if (name == "#Strings") strings = start; else if (name == "#Blob") blobs = start;
                pos += 8 + (name.Length / 4 + 1) * 4;
            }
            if (tables < 0 || strings < 0 || blobs < 0) throw new InvalidDataException();

            // table sizes
            int heap = dll[tables + 6];
            ulong valid = BitConverter.ToUInt64(dll, tables + 8);
            var rows = new int[64];
            pos = tables + 24;
            for (int i = 0; i < 64; i++) if ((valid >> i & 1) != 0) { rows[i] = I32(pos); pos += 4; if (rows[i] < 0 || rows[i] > dll.Length) throw new InvalidDataException(); }
            int S = (heap & 1) != 0 ? 4 : 2, G = (heap & 2) != 0 ? 4 : 2, B = (heap & 4) != 0 ? 4 : 2;
            int T(int t) => rows[t] > 0xffff ? 4 : 2;
            int Coded(int bits, params int[] of) => of.Max(t => rows[t]) >= 1 << (16 - bits) ? 4 : 2;
            int typeDefOrRef = Coded(2, 2, 1, 0x1b), memberParent = Coded(3, 2, 1, 0x1a, 6, 0x1b), attributeType = Coded(3, 6, 0x0a),
                attributeOwner = Coded(5, 6, 4, 1, 2, 8, 9, 0x0a, 0, 0x0e, 0x17, 0x14, 0x11, 0x1a, 0x1b, 0x20, 0x23, 0x26, 0x27, 0x28, 0x2a, 0x2c, 0x2b);
            var columns = new[]
            {
                new[] { 2, S, G, G, G },                                   // 00 Module
                new[] { Coded(2, 0, 0x1a, 0x23, 1), S, S },                // 01 TypeRef: scope, name, namespace
                new[] { 4, S, S, typeDefOrRef, T(4), T(6) },               // 02 TypeDef
                new[] { T(4) }, new[] { 2, S, B },                         // 03 FieldPtr, 04 Field
                new[] { T(6) }, new[] { 4, 2, 2, S, B, T(8) },             // 05 MethodPtr, 06 MethodDef
                new[] { T(8) }, new[] { 2, 2, S },                         // 07 ParamPtr, 08 Param
                new[] { T(2), typeDefOrRef },                              // 09 InterfaceImpl
                new[] { memberParent, S, B },                              // 0A MemberRef: type, name, signature
                new[] { 2, Coded(2, 4, 8, 0x17), B },                      // 0B Constant
                new[] { attributeOwner, attributeType, B },                // 0C CustomAttribute: owner, constructor, value
            };
            var starts = new int[columns.Length];
            var widths = columns.Select(c => c.Sum()).ToArray();
            var offsets = columns.Select(c => c.Select((x, n) => c.Take(n).Sum()).ToArray()).ToArray();
            for (int t = 0; t < columns.Length; t++) { starts[t] = pos; pos = checked(pos + rows[t] * widths[t]); }
            if (pos > dll.Length) throw new InvalidDataException();
            int Cell(int t, int row, int column) // rows count from 1
            {
                if (row < 1 || row > rows[t]) throw new InvalidDataException();
                int o = starts[t] + (row - 1) * widths[t] + offsets[t][column];
                return columns[t][column] == 4 ? I32(o) : U16(o);
            }
            bool Is(int index, byte[] name) // name ends with 0
            {
                int o = checked(strings + index);
                for (int i = 0; i < name.Length; i++) if (dll[o + i] != name[i]) return false;
                return true;
            }
            byte[] type = Encoding.UTF8.GetBytes(attribute + "\0"), space = Encoding.UTF8.GetBytes(nameSpace + "\0");
            // a dll may also bring its own type of this name: BepInEx goes by the name
            var own = new HashSet<int>();
            for (int i = 1; i <= rows[2]; i++)
                if (Is(Cell(2, i, 1), type) && Is(Cell(2, i, 2), space) && own.Add(i) && own.Count > 4) throw new InvalidDataException();
            bool Constructs(int constructor)
            {
                int row = constructor >> 3;
                if ((constructor & 7) == 2) // MethodDef: its type is the one whose range of methods holds it
                    return own.Any(i => row >= Cell(2, i, 5) && (i == rows[2] || row < Cell(2, i + 1, 5)));
                if ((constructor & 7) != 3) return false;                 // not a MemberRef
                int parent = Cell(0x0a, row, 0);
                if ((parent & 7) == 0) return own.Contains(parent >> 3);
                return (parent & 7) == 1 && Is(Cell(1, parent >> 3, 1), type) && Is(Cell(1, parent >> 3, 2), space);
            }
            int Length(ref int o) // compressed number
            {
                int b = dll[o++];
                if ((b & 0x80) == 0) return b;
                if ((b & 0x40) == 0) return (b & 0x3f) << 8 | dll[o++];
                int n = (b & 0x1f) << 24 | dll[o] << 16 | dll[o + 1] << 8 | dll[o + 2];
                o += 3;
                return n;
            }

            for (int i = 1; i <= rows[0x0c]; i++)
            {
                if (!Constructs(Cell(0x0c, i, 1))) continue;
                if (result.Count + damaged >= MaxFound) throw new InvalidDataException();
                try
                {
                    int o = blobs + Cell(0x0c, i, 2);
                    Length(ref o);
                    if (U16(o) != 1) throw new InvalidDataException();
                    o += 2;
                    var values = new string[count];
                    for (int v = 0; v < count; v++)
                    {
                        if (dll[o] == 0xff) { o++; continue; }            // null string
                        int n = Length(ref o);
                        if (n > MaxText) throw new InvalidDataException();
                        values[v] = Encoding.UTF8.GetString(dll, o, n);
                        o += n;
                    }
                    result.Add(values);
                }
                catch (Exception ex) when (ex is InvalidDataException || ex is ArgumentException || ex is IndexOutOfRangeException) { damaged++; }
            }
            return result;
        }
    }
}
