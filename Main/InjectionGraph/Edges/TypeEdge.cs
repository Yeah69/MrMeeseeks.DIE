using MrMeeseeks.DIE.InjectionGraph.Nodes;
using MrMeeseeks.DIE.MsContainer;
using MrMeeseeks.DIE.Utility;
using MrMeeseeks.SourceGeneratorUtility;
using MrMeeseeks.SourceGeneratorUtility.Extensions;

namespace MrMeeseeks.DIE.InjectionGraph.Edges;

internal record CallInformation(ITypeSymbol OriginalType);

internal interface ITypeTargetingEdge
{
    CallInformation? PotentialCallInformation { get; }
    
    IReadOnlyList<ITypeParameterSymbol> TypeParametersForCall { get; }
    
    ITypeSymbol GetReturnedTypeForCall(ITypeNodeFunction function);
}

internal closed class TypeTargetingEdge<T>(
    T source, 
    TypeNode target, 
    
    EdgeRegistry registry,
    TypeParameterUtility typeParameterUtility) 
    : EdgeBase<T, TypeNode>(source, target, registry), ITypeTargetingEdge
    where T : INode
{
    public required CallInformation? PotentialCallInformation { get; init; }
    
    public IReadOnlyList<ITypeParameterSymbol> TypeParametersForCall => 
        typeParameterUtility.ExtractTypeParameters(PotentialCallInformation?.OriginalType ?? Target.Type);

    public ITypeSymbol GetReturnedTypeForCall(ITypeNodeFunction function)
    {
        if (function is not { AsyncReturnType: { } asyncReturnType } || Source is not ConcreteTaskNode)
            return PotentialCallInformation?.OriginalType ?? Target.Type;

        return PotentialCallInformation?.OriginalType is { } originalType
               && asyncReturnType is INamedTypeSymbol { TypeArguments: [{ } innerType] }
               && !CustomSymbolEqualityComparer.Default.Equals(originalType, innerType)
            ? ((INamedTypeSymbol)asyncReturnType.UnboundIfGeneric()).Construct(originalType)
            : asyncReturnType;
    }
}

internal sealed class TypeEdge(
    IConcreteNode source,
    TypeNode target,
    EdgeRegistry registry,
    TypeParameterUtility typeParameterUtility)
    : TypeTargetingEdge<IConcreteNode>(source, target, registry, typeParameterUtility), IInitializer
{
    internal sealed class Factory(TypeNodeManager typeNodeManager, Func<IConcreteNode, TypeNode, CallInformation?, TypeEdge> typeEdgeFactory)
    {
        internal TypeEdge Create(IConcreteNode source, ITypeSymbol targetType)
        {
            var typeNode = typeNodeManager.GetOrAddNode(targetType);
            var potentialCallInformation = CustomSymbolEqualityComparer.Default.Equals(typeNode.Type, targetType)
                ? null
                // At this point we assume that the type are unequal just because of differently named open generic types, since the special equality comparer
                // in the TypeNodeManager ignores them. Therefore, the edge needs the original type for the generated function calls.
                : new CallInformation(targetType);
            return typeEdgeFactory(source, typeNode, potentialCallInformation);
        }
    }

    void IInitializer.Initialize() => 
        Target.AddIncomingTypeEdge(this);
}

internal sealed class TypeTypeEdge(
    (TypeNode Source, TypeNode Target) tuple,
    EdgeRegistry registry,
    TypeParameterUtility typeParameterUtility)
    : TypeTargetingEdge<TypeNode>(tuple.Source, tuple.Target, registry, typeParameterUtility), IInitializer
{
    internal sealed class Factory(TypeNodeManager typeNodeManager, Func<(TypeNode Source, TypeNode Target), CallInformation?, TypeTypeEdge> typeEdgeFactory)
    {
        internal (TypeTypeEdge Edge, TypeNode Target) Create(TypeNode source, ITypeSymbol targetType)
        {
            var target = typeNodeManager.GetOrAddNode(targetType);
            var potentialCallInformation = CustomSymbolEqualityComparer.Default.Equals(target.Type, targetType)
                ? null
                // At this point we assume that the type are unequal just because of differently named open generic types, since the special equality comparer
                // in the TypeNodeManager ignores them. Therefore, the edge needs the original type for the generated function calls.
                : new CallInformation(targetType);
            return (typeEdgeFactory((source, target), potentialCallInformation), target);
        }
    }

    void IInitializer.Initialize() => 
        Target.AddIncomingTypeTypeEdge(this);
}