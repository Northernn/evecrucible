using System.Text;

namespace EveCrucible.Python;

public static class PyRepFormatter
{
    public static string Format(PyRep? rep, int indent = 0)
    {
        if (rep is null)
            return $"{Pad(indent)}<null>";

        return rep switch
        {
            PyNone => $"{Pad(indent)}None",
            PyBool b => $"{Pad(indent)}Bool({b.Value})",
            PyInt i => $"{Pad(indent)}Int({i.Value})",
            PyLong l => $"{Pad(indent)}Long({l.Value})",
            PyFloat f => $"{Pad(indent)}Float({f.Value})",
            PyString s => $"{Pad(indent)}\"{Escape(s.Value)}\"",
            PyWString w => $"{Pad(indent)}W\"{Escape(w.Value)}\"",
            PyBuffer buf => $"{Pad(indent)}Buffer({buf.Data.Length}B)",
            PySubStruct sub => FormatContainer("SubStruct", [sub.Sub], indent),
            PySubStream stream => FormatSubStream(stream, indent),
            PyChecksumedStream cs => FormatChecksumedStream(cs, indent),
            PyTuple tuple => FormatContainer("Tuple", tuple.Items, indent),
            PyList list => FormatContainer("List", list.Items, indent),
            PyDict dict => FormatDict(dict, indent),
            PyObject obj => FormatObject(obj, indent),
            PyObjectEx objEx => FormatObjectEx(objEx, indent),
            _ => $"{Pad(indent)}{rep.Kind}"
        };
    }

    private static string FormatContainer(string label, IReadOnlyList<PyRep> items, int indent)
    {
        if (items.Count == 0)
            return $"{Pad(indent)}{label}[]";

        var sb = new StringBuilder();
        sb.AppendLine($"{Pad(indent)}{label}[");
        foreach (var item in items)
            sb.AppendLine(Format(item, indent + 2));
        sb.Append($"{Pad(indent)}]");
        return sb.ToString();
    }

    private static string FormatDict(PyDict dict, int indent)
    {
        if (dict.Entries.Count == 0)
            return $"{Pad(indent)}Dict{{}}";

        var sb = new StringBuilder();
        sb.AppendLine($"{Pad(indent)}Dict{{");
        foreach (var (key, value) in dict.Entries)
        {
            sb.AppendLine($"{Pad(indent + 2)}Key: {Format(key).TrimStart()}");
            sb.AppendLine($"{Pad(indent + 2)}Val: {Format(value).TrimStart()}");
        }
        sb.Append($"{Pad(indent)}}}");
        return sb.ToString();
    }

    private static string FormatSubStream(PySubStream stream, int indent)
    {
        if (stream.Decoded is null)
            return $"{Pad(indent)}SubStream({stream.RawData.Length}B)";

        var sb = new StringBuilder();
        sb.AppendLine($"{Pad(indent)}SubStream({stream.RawData.Length}B) =>");
        sb.Append(Format(stream.Decoded, indent + 2));
        return sb.ToString();
    }

    private static string FormatChecksumedStream(PyChecksumedStream stream, int indent)
    {
        var header = $"{Pad(indent)}ChecksumedStream(0x{stream.Checksum:X8}, {stream.RawData.Length}B)";
        if (stream.Decoded is null)
            return header;

        return $"{header} =>{Environment.NewLine}{Format(stream.Decoded, indent + 2)}";
    }

    private static string FormatObject(PyObject obj, int indent)
    {
        var kind = obj.IsType2 ? "Object2" : "Object";
        var sb = new StringBuilder();
        sb.AppendLine($"{Pad(indent)}{kind}(\"{Escape(obj.TypeName)}\")");
        sb.Append(Format(obj.Args, indent + 2));
        return sb.ToString();
    }

    private static string FormatObjectEx(PyObjectEx objEx, int indent)
    {
        var kind = objEx.IsType2 ? "ObjectEx2" : "ObjectEx";
        var sb = new StringBuilder();
        sb.AppendLine($"{Pad(indent)}{kind}(");
        sb.AppendLine($"{Pad(indent + 2)}Header: {Format(objEx.Header).TrimStart()}");
        if (objEx.ListData.Count > 0)
            sb.AppendLine(FormatContainer("List", objEx.ListData, indent + 2));
        if (objEx.DictData.Count > 0)
            sb.AppendLine(FormatDict(new PyDict(new Dictionary<PyRep, PyRep>(objEx.DictData)), indent + 2));
        sb.Append($"{Pad(indent)})");
        return sb.ToString();
    }

    private static string Pad(int indent) => new(' ', indent);

    private static string Escape(string value) =>
        value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
}
