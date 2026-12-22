using MrMeeseeks.DIE.InjectionGraph.Edges;
using MrMeeseeks.DIE.InjectionGraph.Nodes;
using MrMeeseeks.DIE.MsContainer;
using MrMeeseeks.DIE.Utility;
using MrMeeseeks.SourceGeneratorUtility.Extensions;

namespace MrMeeseeks.DIE.InjectionGraph.CodeGeneration.ConcreteNodeGenerators;

internal sealed class InjectionNodeGenerator(
    ConcreteNodeCodeGeneratorDispatcher concreteNodeCodeGeneratorDispatcher,
    FunctionUtility functionUtility,
    ReferenceGenerator referenceGenerator,
    TypeParameterUtility typeParameterUtility) 
    : IContainerInstance
{
    public string GenerateForInjectionNode(StringBuilder code, TypeNode node, ITypeTargetingEdge incomingTypeTargetingEdge, bool sync) => 
        concreteNodeCodeGeneratorDispatcher.GenerateForInjectionNode(code, node, incomingTypeTargetingEdge, sync);

    public string CallFunctionOrGenerateForInjectionNode(StringBuilder code, TypeEdge edge, bool sync, bool? notAwaitOverride = null) 
    {
        var node = edge.Target;
        var maybeFunction = sync 
            ? node.SyncFunction 
            : node.AsyncFunction;

        if (maybeFunction is not { } function) 
            return GenerateForInjectionNode(code, node, edge, sync: sync);
        
        var prefix = edge.GetReturnedTypeForCall(function).FullName();
        
        var resultReference = referenceGenerator.Generate(function.RootNode.Type);
        var maybeAwait = !sync && notAwaitOverride is null or false 
            ? "await "
            : " ";
        code.AppendLine($"{prefix} {resultReference} = {maybeAwait}{functionUtility.GenerateFunctionCall(function, edge, doScopedInstance: true, doScopeRoot: true)};");
        return resultReference;
    }

    public string CallFunctionOrGenerateForInjectionNode(StringBuilder code, TypeNode node, ITypeTargetingEdge edge, INode source, bool sync, ITypeSymbol originalType)
    {
        var maybeFunction = sync 
            ? node.SyncFunction 
            : node.AsyncFunction;

        if (maybeFunction is not { } function) 
            return GenerateForInjectionNode(code, node, edge, sync: sync);
        
        var prefix = function is { AsyncReturnType: {} asyncReturnType} && source is ConcreteTaskNode 
            ? asyncReturnType.FullName()
            : originalType.FullName();
        
        var originalTypeParameters = typeParameterUtility.ExtractTypeParameters(originalType);
        
        var resultReference = referenceGenerator.Generate(function.RootNode.Type);
        var maybeAwait = !sync
            ? "await "
            : " ";
        code.AppendLine($"{prefix} {resultReference} = {maybeAwait}{functionUtility.GenerateFunctionCall(function, originalTypeParameters, doScopedInstance: true, doScopeRoot: true)};");
        return resultReference;
    }
}
