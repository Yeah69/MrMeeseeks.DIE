using Microsoft.CodeAnalysis.CSharp;
using MrMeeseeks.DIE.InjectionGraph.Edges;
using MrMeeseeks.DIE.MsContainer;
using MrMeeseeks.SourceGeneratorUtility;
using MrMeeseeks.SourceGeneratorUtility.Extensions;

namespace MrMeeseeks.DIE.InjectionGraph.CodeGeneration;

internal sealed class FunctionUtility(
    ReferenceGenerator referenceGenerator,
    ContextGenerator contextGenerator,
    WellKnownTypes wellKnownTypes,
    WellKnownTypesCollections wellKnownTypesCollections)
    : IContainerInstance
{
    internal string DoScopedInstanceParameterName { get; } = referenceGenerator.Generate("doScopedInstance");
    internal string DoScopeRootParameterName { get; } = referenceGenerator.Generate("doScopeRoot");
    private readonly Dictionary<IFunction, string> _namesMap = [];
    
    internal string GetName(IFunction function)
    {
        return _namesMap[function] = _namesMap.TryGetValue(function, out var name) 
            ? name 
            : GenerateName();

        string GenerateName()
        {
            var async = function.Sync ? "" : "Async";
            return function switch
            {
                CreateEntryFunction { Name: var n } => n,
                FunctorEntryFunction functorEntryFunction => referenceGenerator.Generate("CreateEntry", functorEntryFunction.SyncReturnType, async),
                ScopeRootFunction scopeRootFunction => referenceGenerator.Generate("CreateRoot", scopeRootFunction.SyncReturnType, async),
                ScopedInstanceFunction when function.Sync => ScopedInstanceInterfaceDescription.SyncFunctionName,
                ScopedInstanceFunction when !function.Sync => ScopedInstanceInterfaceDescription.AsyncFunctionName,
                _ => referenceGenerator.Generate("Create", function.SyncReturnType, async)
            };
        }
    }
    
    internal ITypeSymbol MakeItAnAsyncReturnType(ITypeSymbol syncReturnType) =>
        CustomSymbolEqualityComparer.Default.Equals(syncReturnType.OriginalDefinition, wellKnownTypesCollections.IAsyncEnumerable1)
        ? syncReturnType /* IAsyncEnumerable<T> is an async wrapper already */
        : wellKnownTypes.ValueTask1 is not null
            ? wellKnownTypes.ValueTask1.Construct(syncReturnType)
            : wellKnownTypes.Task1.Construct(syncReturnType);
    
    internal string GenerateFunctionCall(IFunction function, ITypeTargetingEdge edge, bool doScopedInstance, bool doScopeRoot) => 
        GenerateFunctionCall(function, edge.TypeParametersForCall, doScopedInstance, doScopeRoot);

    internal string GenerateFunctionCall(IFunction function, IReadOnlyList<ITypeParameterSymbol> typeParameterSymbols, bool doScopedInstance, bool doScopeRoot)
    {
        var typeParameters = typeParameterSymbols switch
        {
            [] => "",
            [..] tp => $"<{string.Join(", ", tp.Select(p => p.Name))}>"
        };
        var parameters = string.Join(
            ", ", 
            contextGenerator.ParameterName, 
            GenerateBoolParameter(DoScopedInstanceParameterName, doScopedInstance),
            GenerateBoolParameter(DoScopeRootParameterName, doScopeRoot));
        
        return $"{GetName(function)}{typeParameters}({parameters})";

        string GenerateBoolParameter(string label, bool value) =>
            $"{label}: {(value ? Constants.TrueKeyword : Constants.FalseKeyword)}";
    }

    internal string GenerateHeader(IFunction function)
    {
        var accessibility =
            function is { Accessibility: { } acc, ExplicitInterface: var explicitInterface }
            && explicitInterface.Equals(ExplicitInterfaceDescription.None4.Instance)
                ? $"{SyntaxFacts.GetText(acc)} "
                : "";
        var asyncModifier = function.Sync
            ? ""
            : "async ";
        var explicitInterfaceFullName = function.ExplicitInterface switch
            {
                ExplicitInterfaceDescription.Generated generated => $"{generated.TypeFullName}.",
                ExplicitInterfaceDescription.KnownType knownType => knownType.Type.FullName(),
                ExplicitInterfaceDescription.None4 => ""
            };
        var typeParameters = "";
        var typeParametersConstraints = "";
        if (function.TypeParameters.Length != 0)
        {
            typeParameters = $"<{string.Join(", ", function.TypeParameters.Select(p => p.Name))}>";
            typeParametersConstraints = string.Join("", function
                .TypeParameters
                .Where(p => p.HasValueTypeConstraint 
                            || p.HasReferenceTypeConstraint
                            || p.HasNotNullConstraint 
                            || p.HasUnmanagedTypeConstraint
                            || p.HasConstructorConstraint
                            || p.ConstraintTypes.Length > 0)
                .Select(p =>
                {
                    var constraints = new List<string>();
                    if (p.HasUnmanagedTypeConstraint)
                        constraints.Add("unmanaged");
                    else if (p.HasValueTypeConstraint)
                        constraints.Add("struct");
                    else if (p.HasReferenceTypeConstraint)
                        constraints.Add($"class{(p.ReferenceTypeConstraintNullableAnnotation == NullableAnnotation.Annotated ? "?" : "")}");
                    if (p.HasNotNullConstraint)
                        constraints.Add("notnull");
                    constraints.AddRange(p.ConstraintTypes.Select((t, i) => t.WithNullableAnnotation(p.ConstraintNullableAnnotations[i]).FullName()));
                    if (p.HasConstructorConstraint)
                        constraints.Add("new()");
                    return $"{Environment.NewLine}where {p.Name} : {string.Join(", ", constraints)}";
                }));
        }

        var parametersText = function switch
        {
            CreateEntryFunction { Parameters: var parameters} => string.Join(", ", parameters.Select(t => $"{t.Type.FullName()} {t.Name}")),
            _ => $"{contextGenerator.FullNameAndParameterName}, {wellKnownTypes.Boolean.FullName()} {DoScopedInstanceParameterName}, {wellKnownTypes.Boolean.FullName()} {DoScopeRootParameterName}"
        };
        var functionName = $"{GetName(function)}";
        var returnType = (function.AsyncReturnType ?? function.SyncReturnType).FullName();
        return $"{accessibility}{asyncModifier}{returnType} {explicitInterfaceFullName}{functionName}{typeParameters}({parametersText}){typeParametersConstraints}";
    }
}