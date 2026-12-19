using Azrng.JSqlParser.Parser;
using Azrng.JSqlParser.Statement.Select;

namespace Azrng.JSqlParser.Expression;

/// <summary>
/// ClickHouse COLUMNS(...) 变换器（#2631/#2635）：
/// COLUMNS(expr) [APPLY f] [EXCEPT (cols)] [REPLACE item AS col, ...]，变换器可组合。
/// </summary>
public class ColumnsExpression : ASTNodeAccessImpl, IExpression
{
    private enum TransformerKind
    {
        Apply,
        Except,
        Replace
    }

    private sealed class Transformer
    {
        public TransformerKind Kind { get; }
        public IExpression? Apply { get; }
        public List<string>? Except { get; }
        public List<SelectItem>? Replace { get; }

        public Transformer(TransformerKind kind, IExpression? apply = null, List<string>? except = null,
            List<SelectItem>? replace = null)
        {
            Kind = kind;
            Apply = apply;
            Except = except;
            Replace = replace;
        }
    }

    private readonly List<Transformer> _transformers = new();

    /// <summary>COLUMNS(...) 内的匹配表达式（正则字符串或 *）。</summary>
    public required IExpression Pattern { get; set; }

    /// <summary>APPLY f 的函数表达式，未指定时为 null。</summary>
    public IExpression? Apply { get; set; }

    /// <summary>EXCEPT 排除列名列表，未指定时为 null。</summary>
    public List<string>? Except { get; set; }

    /// <summary>REPLACE 替换项列表（selectItem 形式，如 x AS c），未指定时为 null。</summary>
    public List<SelectItem>? Replace { get; set; }

    internal void AddApply(IExpression expression)
    {
        Apply = expression;
        _transformers.Add(new Transformer(TransformerKind.Apply, apply: expression));
    }

    internal void AddExcept(List<string> except)
    {
        Except = except;
        _transformers.Add(new Transformer(TransformerKind.Except, except: except));
    }

    internal void AddReplace(List<SelectItem> replace)
    {
        Replace = replace;
        _transformers.Add(new Transformer(TransformerKind.Replace, replace: replace));
    }

    internal IEnumerable<SelectItem> GetAllReplaceItems()
    {
        if (_transformers.Count == 0)
        {
            if (Replace != null)
                foreach (var item in Replace) yield return item;
            yield break;
        }

        foreach (var transformer in _transformers)
        {
            if (transformer.Kind != TransformerKind.Replace || transformer.Replace == null)
                continue;

            foreach (var item in transformer.Replace)
                yield return item;
        }
    }

    internal IEnumerable<IExpression> GetAllApplyExpressions()
    {
        if (_transformers.Count == 0)
        {
            if (Apply != null) yield return Apply;
            yield break;
        }

        foreach (var transformer in _transformers)
        {
            if (transformer.Kind == TransformerKind.Apply && transformer.Apply != null)
                yield return transformer.Apply;
        }
    }

    public T Accept<T, S>(IExpressionVisitor<T> visitor, S context) => visitor.Visit(this, context);

    public override string ToString()
    {
        var sb = new System.Text.StringBuilder("COLUMNS(").Append(Pattern).Append(')');
        if (_transformers.Count > 0)
        {
            foreach (var transformer in _transformers)
            {
                switch (transformer.Kind)
                {
                    case TransformerKind.Apply when transformer.Apply != null:
                        sb.Append(" APPLY ").Append(transformer.Apply);
                        break;
                    case TransformerKind.Except when transformer.Except is { Count: > 0 }:
                        sb.Append(" EXCEPT (").Append(string.Join(", ", transformer.Except)).Append(')');
                        break;
                    case TransformerKind.Replace when transformer.Replace is { Count: > 0 }:
                        sb.Append(" REPLACE ").Append(string.Join(", ", transformer.Replace));
                        break;
                }
            }
        }
        else
        {
            if (Apply != null) sb.Append(" APPLY ").Append(Apply);
            if (Except is { Count: > 0 }) sb.Append(" EXCEPT (").Append(string.Join(", ", Except)).Append(')');
            if (Replace is { Count: > 0 }) sb.Append(" REPLACE ").Append(string.Join(", ", Replace));
        }
        return sb.ToString();
    }
}
