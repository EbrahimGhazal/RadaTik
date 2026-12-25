using System.Text;

namespace RadaTik.Services.MikroTikProgramming.RouterOs;

/// <summary>يبني سكربت RouterOS معلّقاً وقابلاً للاستيراد. لا يتصل بالجهاز.</summary>
public sealed class RouterOsScriptBuilder
{
    private readonly StringBuilder _sb = new();
    private readonly bool _additive;

    public RouterOsScriptBuilder(bool additive)
    {
        _additive = additive;
    }

    public bool Additive => _additive;

    public RouterOsScriptBuilder Comment(string text)
    {
        _sb.Append("# ").Append(text).AppendLine();
        return this;
    }

    public RouterOsScriptBuilder Blank()
    {
        _sb.AppendLine();
        return this;
    }

    public RouterOsScriptBuilder Section(string title)
    {
        Blank();
        _sb.Append("# --- ").Append(title).AppendLine(" ---");
        return this;
    }

    public RouterOsScriptBuilder Line(string command)
    {
        _sb.AppendLine(command);
        return this;
    }

    public RouterOsScriptBuilder Add(string path, string args, string tag)
    {
        _sb.Append(path).Append(" add ").Append(args)
            .Append(" comment=").Append(RouterOsText.Quote("RADATIK:" + tag))
            .AppendLine();
        return this;
    }

    public RouterOsScriptBuilder Set(string path, string args)
    {
        _sb.Append(path).Append(" set ").Append(args).AppendLine();
        return this;
    }

    /// <summary>في وضع الإضافة ينفّذ الأمر فقط إذا لم يجد العنصر.</summary>
    public RouterOsScriptBuilder AddIfMissing(string findExpr, string addCommand)
    {
        if (!_additive)
        {
            return Line(addCommand);
        }

        _sb.Append(":if ([:len [").Append(findExpr).Append("]] = 0) do={")
            .Append(addCommand).AppendLine("}");
        return this;
    }

    public override string ToString() => _sb.ToString().TrimEnd() + Environment.NewLine;
}
