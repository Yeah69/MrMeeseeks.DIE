namespace MrMeeseeks.DIE.InjectionGraph.Nodes;

/// <summary>
/// Ignores ITypeParameterSymbol instances.
/// </summary>
internal sealed class ConcreteNodeDataSymbolEqualityComparer : IEqualityComparer<ISymbol?>
{
    private readonly bool _considerNullability;
    private readonly SymbolEqualityComparer _originalSymbolEqualityComparer;
    
    public static readonly ConcreteNodeDataSymbolEqualityComparer Default = new (false);
    public static readonly ConcreteNodeDataSymbolEqualityComparer IncludeNullability = new (true);

    private ConcreteNodeDataSymbolEqualityComparer(bool considerNullability)
    {
        _considerNullability = considerNullability;
        _originalSymbolEqualityComparer = considerNullability
            ? SymbolEqualityComparer.IncludeNullability
            : SymbolEqualityComparer.Default;
    }

    public bool Equals(ISymbol? x, ISymbol? y)
    {
        return (x, y) switch
        {
            (INamedTypeSymbol xN, INamedTypeSymbol yN) => InnerEqualsNamed(xN, yN),
            (ITypeParameterSymbol, ITypeParameterSymbol) => true,
            _ => _originalSymbolEqualityComparer.Equals(x, y)
        };

        bool InnerEqualsNamed(INamedTypeSymbol xNamed, INamedTypeSymbol yNamed, bool considerTypeArguments = true)
        {
            if (xNamed is IErrorTypeSymbol || yNamed is IErrorTypeSymbol) 
                return _originalSymbolEqualityComparer.Equals(x, y);

            var maybeXContaining = xNamed.ContainingType;
            var maybeYContaining = yNamed.ContainingType;
            if (maybeXContaining is not null && maybeYContaining is null
                || maybeXContaining is null && maybeYContaining is not null
                || maybeXContaining is not null && maybeYContaining is not null && !Equals(maybeXContaining, maybeYContaining))
                return false;
            
            return _originalSymbolEqualityComparer.Equals(xNamed.ContainingNamespace, yNamed.ContainingNamespace) 
                   && xNamed.Name == yNamed.Name 
                   && xNamed.TypeArguments.Length == yNamed.TypeArguments.Length 
                   && (!considerTypeArguments || xNamed.TypeArguments.Zip(yNamed.TypeArguments, Equals).All(b => b))
                   && (!_considerNullability 
                       // either both annotated
                       || xNamed.NullableAnnotation == NullableAnnotation.Annotated && yNamed.NullableAnnotation == NullableAnnotation.Annotated
                       // or both not annotated
                       || xNamed.NullableAnnotation != NullableAnnotation.Annotated && yNamed.NullableAnnotation != NullableAnnotation.Annotated);
        }
    }

    public int GetHashCode(ISymbol? obj)
    {
        var hash = new HashCode();
        Inner(obj, ref hash);
        return hash.ToHashCode();

        void Inner(ISymbol? o, ref HashCode hc)
        {
            switch (o)
            {
                case ITypeParameterSymbol:
                    hc.Add(69); // Nice
                    return;
                case INamedTypeSymbol nts:
                {
                    hc.Add(nts.ContainingNamespace);
                    hc.Add(nts.ContainingType);
                    hc.Add(nts.Name);
                    foreach (var ntsTypeArgument in nts.TypeArguments)
                    {
                        Inner(ntsTypeArgument, ref hc);
                    }
                    return;
                }
                default:
                    hc.Add(_originalSymbolEqualityComparer.GetHashCode(o));
                    break;
            }
        }
    }
}