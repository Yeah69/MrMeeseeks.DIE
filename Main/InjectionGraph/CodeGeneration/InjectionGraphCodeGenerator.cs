using MrMeeseeks.DIE.InjectionGraph.CodeGeneration.ConcreteNodeGenerators;
using MrMeeseeks.DIE.InjectionGraph.Edges;
using MrMeeseeks.DIE.InjectionGraph.Nodes;
using MrMeeseeks.DIE.Utility;
using MrMeeseeks.SourceGeneratorUtility;
using MrMeeseeks.SourceGeneratorUtility.Extensions;

namespace MrMeeseeks.DIE.InjectionGraph.CodeGeneration;

internal sealed class InjectionGraphCodeGenerator(
    ContainerInfo containerInfo,
    ConcreteFunctorNodeManager concreteFunctorNodeManager,
    ConcreteEntryFunctionNodeManager concreteEntryFunctionNodeManager,
    ConcretePrivateFunctionNodeManager concretePrivateFunctionNodeManager,
    InjectionGraphBuilder injectionGraphBuilder,
    InjectionNodeGenerator injectionNodeGenerator,
    ScopeNodeBaseCodeGenerator scopeNodeBaseCodeGenerator,
    ScopeNodeManager scopeNodeManager,
    FunctionUtility functionUtility,
    OverrideContextManager overrideContextManager,
    ContextGenerator contextGenerator,
    TypeSymbolUtility typeSymbolUtility,
    ReferenceGenerator referenceGenerator,
    Func<ITypeSymbol, string, (ITypeSymbol Type, string Name)[], CreateEntryFunction> createEntryFunctionFactory,
    Func<ITypeSymbol, FunctorEntryFunction> functorEntryFunctionFactory,
    SharedNameRegistry sharedNameRegistry,
    WellKnownTypes wellKnownTypes) : IDisposable
{
    private readonly StringBuilder _code = new();

    public string Generate()
    {
        _code.AppendLine("#nullable enable");
        if (containerInfo.Namespace is not null)
            _code.AppendLine(
                $$"""
                  namespace {{containerInfo.Namespace}}
                  {
                  """);
        
        foreach (var nestingParentName in containerInfo.ContainingTypeNames)
        {
            _code.AppendLine(
                $$"""
                  partial class {{nestingParentName}}
                  {
                  """);
        }
        
        var genericParameters = containerInfo.ContainerType.TypeParameters.Any()
            ? $"<{string.Join(", ", containerInfo.ContainerType.TypeParameters.Select(p => p.Name))}>"
            : "";
        
        var inheritanceElements = scopeNodeBaseCodeGenerator.GetInheritanceHeaderElements(scopeNodeManager.ContainerScopeNode, isContainer: true);
        
        var inheritance = inheritanceElements.Any()
            ? $" : {string.Join(", ", inheritanceElements)}"
            : "";

        _code.AppendLine(
            $$"""
              sealed partial class {{containerInfo.Name}}{{genericParameters}}{{inheritance}}
              {
              """);
        
        contextGenerator.GenerateContextClass(_code);

        scopeNodeBaseCodeGenerator.GenerateInterface(_code);

        var constructors = containerInfo.ContainerType.GetMembers().OfType<IMethodSymbol>()
            .Where(ms => ms.MethodKind == MethodKind.Constructor);

        foreach (var constructor in constructors)
        {
            var containerReference = referenceGenerator.Generate("container");
            _code.AppendLine(
                $$"""
                  public static {{containerInfo.ContainerType.FullName()}} {{Constants.CreateContainerFunctionName}}({{string.Join(", ", constructor.Parameters.Select(p => $"{p.Type.FullName()} {p.Name}"))}})
                  {
                  {{containerInfo.ContainerType.FullName()}} {{containerReference}} = new {{containerInfo.ContainerType.FullName()}}({{string.Join(", ", constructor.Parameters.Select(p => p.Name))}});
                  """);
            // ToDo add initialized instances
            _code.AppendLine(
                $$"""
                  return {{containerReference}};
                  }
                  """);
        }
        
        scopeNodeBaseCodeGenerator.GenerateScopedInstanceFunctions(_code, scopeNodeManager.ContainerScopeNode, Constants.ThisKeyword);

        var typeEdgesGettingFunctorEntry = concreteFunctorNodeManager.AllNodes
            .Select(n => n.ReturnedElement)
            .Distinct();
        foreach (var typeEdge in typeEdgesGettingFunctorEntry)
        {
            var typeNode = typeEdge.Target;
            var function = functorEntryFunctionFactory(typeNode.Type);
            var functionName = functionUtility.GetName(function);
            _code.AppendLine(
                $$"""
                  {{functionUtility.GenerateHeader(function)}}
                  {
                  """);
            if (typeNode.SyncFunction is { } nextFunction)
                _code.AppendLine($"return {functionUtility.GenerateFunctionCall(nextFunction, typeEdge, doScopedInstance: true, doScopeRoot: true)};");
            else if (typeSymbolUtility.IsTaskType(typeNode.Type) && typeNode.OutgoingConcreteEdges is [{ Target: ConcreteTaskNode { InnerEdge.Target.AsyncFunction: {} nextFunction0 } }])
            {
                if (CustomSymbolEqualityComparer.Default.Equals(typeNode.Type.OriginalDefinition, nextFunction0.AsyncReturnType?.OriginalDefinition))
                    _code.AppendLine($"return {functionUtility.GenerateFunctionCall(nextFunction0, typeEdge, doScopedInstance: true, doScopeRoot: true)};");
                else if (CustomSymbolEqualityComparer.Default.Equals(wellKnownTypes.ValueTask1, nextFunction0.AsyncReturnType?.OriginalDefinition))
                    _code.AppendLine($"return {functionUtility.GenerateFunctionCall(nextFunction0, typeEdge, doScopedInstance: true, doScopeRoot: true)}.AsTask();");
                else if (CustomSymbolEqualityComparer.Default.Equals(wellKnownTypes.Task1, nextFunction0.AsyncReturnType?.OriginalDefinition))
                    _code.AppendLine($"return new {typeNode.Type.FullName()}({functionUtility.GenerateFunctionCall(nextFunction0, typeEdge, doScopedInstance: true, doScopeRoot: true)});");
            }
            else
                _code.AppendLine($"throw new Exception(\"No function found for type {typeNode.Type.FullName()} during code generation.\");");
            
            _code.AppendLine("}");
            sharedNameRegistry.AddEntryFunctionsForFunctorsMapping(typeNode.Type, functionName);
        }

        foreach (var functionNode in concretePrivateFunctionNodeManager.AllNodes)
        {
            if (functionNode.ReturnType.Target.SyncFunction is {} syncFunction)
                GenerateFunction(syncFunction, functionNode.ReturnType);
            if (functionNode.ReturnType.Target.AsyncFunction is {} asyncFunction)
                GenerateFunction(asyncFunction, functionNode.ReturnType);
            continue;
            
            void GenerateFunction(ITypeNodeFunction function, ITypeTargetingEdge edge)
            {
                _code.AppendLine(
                    $$"""
                      {{functionUtility.GenerateHeader(function)}}
                      {
                      """);
            
                var rootNode = function.RootNode;

                scopeNodeBaseCodeGenerator.GenerateScopeRootEntry(_code, rootNode, sync: function.Sync);
                scopeNodeBaseCodeGenerator.GenerateScopedInstanceEntry(_code, rootNode, sync: function.Sync);

                var rootReference = injectionNodeGenerator.GenerateForInjectionNode(_code, rootNode, edge, sync: function.Sync);
                if (!rootNode.OutgoingConcreteEdges.Any(e => e.Target is ConcreteEnumerableNodeBase))
                    _code.AppendLine($"return {rootReference};");
                _code.AppendLine("}");
            }
        }

        var entryCreateFunctionsMap = concreteEntryFunctionNodeManager.AllNodes
            .ToImmutableDictionary(x => x.Data.Name, x => x);
        
        foreach (var (_, name, parameters, _) in containerInfo.CreateFunctionData)
        {
            if (entryCreateFunctionsMap.TryGetValue(name, out var entryFunctionNode)
                && overrideContextManager.TryGetContext(parameters, out var overrideContext))
            {
                var parametersWithName = parameters.Select(p => (Type: p, Name: referenceGenerator.Generate(p))).ToArray();
                var overridesName = sharedNameRegistry.GetOverrideContextName(overrideContext);
                var overridesAssignment = overrideContext is OverrideContext.Any any 
                    ? string.Join(", ", any.Overrides.Select(p => parametersWithName.First(t => t.Type.Equals(p)).Name))
                    : "";
                var createEntryFunction = createEntryFunctionFactory(entryFunctionNode.Data.ReturnType, name, parametersWithName);
                _code.AppendLine(
                    $$"""
                      {{functionUtility.GenerateHeader(createEntryFunction)}}
                      {
                      {{contextGenerator.FullNameAndParameterName}} = {{contextGenerator.GenerateInstanceCreation(overrideInstanceCreation: $"new {overridesName}({overridesAssignment})", outwardFacingTypeNumber: "0", caseNumber: "0", key: "null", containerNode: Constants.ThisKeyword, transientScopeNode: Constants.ThisKeyword, scopeNode: Constants.ThisKeyword, scopeNodeName: $"\"{containerInfo.Name}\"")}};
                      """);
                var reference = injectionNodeGenerator.CallFunctionOrGenerateForInjectionNode(_code, entryFunctionNode.ReturnType, sync: true);
                _code.AppendLine($"return {reference};");
                _code.AppendLine("}");
                
            }
        }

        var overrideGenericTypeName = referenceGenerator.Generate("TValue");
        if (overrideContextManager.AllOverrideContexts.Any(o => o is OverrideContext.Any))
            _code.AppendLine(
                $$"""
                  private interface {{sharedNameRegistry.IOverrideInterfaceName}}<{{overrideGenericTypeName}}>
                  {
                  {{overrideGenericTypeName}} Value();
                  }
                  """);
        
        foreach (var overrideContext in overrideContextManager.AllOverrideContexts)
        {
            switch (overrideContext)
            {
                case OverrideContext.None0:
                    var noneTypeName = sharedNameRegistry.GetOverrideContextName(overrideContext);
                    _code.AppendLine($"private record {noneTypeName};");
                    break;
                case OverrideContext.Any any:
                    var anyTypeName = sharedNameRegistry.GetOverrideContextName(overrideContext);
                    var properties = any.Overrides.Select((o, i) => $"{o.FullName()} Value{i}");
                    var interfaceAssignments = any.Overrides.Select(o => $"{sharedNameRegistry.IOverrideInterfaceName}<{o.FullName()}>");
                    _code.AppendLine($"private record {anyTypeName}({string.Join(", ", properties)}) : {string.Join(", ", interfaceAssignments)}");
                    _code.AppendLine("{");
                    var i = 0;
                    foreach (var overrideType in any.Overrides)
                        _code.AppendLine($"{overrideType.FullName()} {sharedNameRegistry.IOverrideInterfaceName}<{overrideType.FullName()}>.Value() => Value{i++};");
                    _code.AppendLine("}");
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }
        
        foreach (var scopeNode in scopeNodeManager.TransientScopes)
        {
            var scopeInheritanceElements = scopeNodeBaseCodeGenerator.GetInheritanceHeaderElements(scopeNode, isContainer: false);
            var scopeInheritance = scopeInheritanceElements.Any()
                ? $" : {string.Join(", ", scopeInheritanceElements)}"
                : "";
            var containerReference = scopeNodeBaseCodeGenerator.ScopeNodeToContainerPropertyReference[scopeNode];
            
            _code.AppendLine($"{Constants.PrivateKeyword} partial class {scopeNode.Name}{scopeInheritance}");
            _code.AppendLine("{");
            _code.AppendLine($"{Constants.InternalKeyword} {containerInfo.FullName} {containerReference} {{ {Constants.PrivateKeyword} get; set; }} = {Constants.NullKeyword}!;");
            
            scopeNodeBaseCodeGenerator.GenerateScopeRootFunctions(_code, scopeNode, containerReference);
            scopeNodeBaseCodeGenerator.GenerateScopedInstanceFunctions(_code, scopeNode, containerReference);

            // ToDo replace with real disposal handling
            _code.AppendLine("public void Dispose() {}");
            if (wellKnownTypes.IAsyncDisposable is not null)
                _code.AppendLine("public global::System.Threading.Tasks.ValueTask DisposeAsync() => global::System.Threading.Tasks.ValueTask.CompletedTask;");
            
            _code.AppendLine("}");
        }
        
        foreach (var scopeNode in scopeNodeManager.Scopes)
        {
            var scopeInheritanceElements = scopeNodeBaseCodeGenerator.GetInheritanceHeaderElements(scopeNode, isContainer: false);
            var scopeInheritance = scopeInheritanceElements.Any()
                ? $" : {string.Join(", ", scopeInheritanceElements)}"
                : "";
            var containerReference = scopeNodeBaseCodeGenerator.ScopeNodeToContainerPropertyReference[scopeNode];
            
            _code.AppendLine($"{Constants.PrivateKeyword} partial class {scopeNode.Name}{scopeInheritance}");
            _code.AppendLine("{");
            _code.AppendLine($"{Constants.InternalKeyword} {containerInfo.FullName} {containerReference} {{ {Constants.PrivateKeyword} get; set; }} = {Constants.NullKeyword}!;");
            
            scopeNodeBaseCodeGenerator.GenerateScopeRootFunctions(_code, scopeNode, containerReference);
            scopeNodeBaseCodeGenerator.GenerateScopedInstanceFunctions(_code, scopeNode, containerReference);

            // ToDo replace with real disposal handling
            _code.AppendLine("public void Dispose() {}");
            if (wellKnownTypes.IAsyncDisposable is not null)
                _code.AppendLine("public global::System.Threading.Tasks.ValueTask DisposeAsync() => global::System.Threading.Tasks.ValueTask.CompletedTask;");
            
            _code.AppendLine("}");
        }

        // ToDo replace with real disposal handling
        _code.AppendLine("public void Dispose() {}");
        if (wellKnownTypes.IAsyncDisposable is not null)
            _code.AppendLine("public global::System.Threading.Tasks.ValueTask DisposeAsync() => global::System.Threading.Tasks.ValueTask.CompletedTask;");
            

        _code.AppendLine("}");

        _code.AppendLine(string.Join(Environment.NewLine, Enumerable.Repeat("}", containerInfo.ContainingTypeNames.Length)));

        if (containerInfo.Namespace is not null)
            _code.AppendLine("}");
        
        _code.AppendLine("#nullable disable");
        
        return _code.ToString();
    }

    public void Dispose()
    {
        // TODO release managed resources here
    }
}