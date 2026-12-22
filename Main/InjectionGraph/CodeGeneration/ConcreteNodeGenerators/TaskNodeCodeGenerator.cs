using System.Threading.Tasks;
using MrMeeseeks.DIE.InjectionGraph.Nodes;
using MrMeeseeks.DIE.MsContainer;
using MrMeeseeks.SourceGeneratorUtility;
using MrMeeseeks.SourceGeneratorUtility.Extensions;

namespace MrMeeseeks.DIE.InjectionGraph.CodeGeneration.ConcreteNodeGenerators;

internal sealed class TaskNodeCodeGenerator : IConcreteNodeCodeGenerator<ConcreteTaskNode>, IScopeInstance
{
    private readonly Lazy<InjectionNodeGenerator> _injectionNodeGenerator;
    private readonly ReferenceGenerator _referenceGenerator;
    private readonly WellKnownTypes _wellKnownTypes;

    internal TaskNodeCodeGenerator(
        Lazy<InjectionNodeGenerator> injectionNodeGenerator,
        ReferenceGenerator referenceGenerator,
        WellKnownTypes wellKnownTypes)
    {
        _injectionNodeGenerator = injectionNodeGenerator;
        _referenceGenerator = referenceGenerator;
        _wellKnownTypes = wellKnownTypes;
    }

    public string Generate(StringBuilder code, TypeNode typeNode, ConcreteTaskNode concreteNode, bool sync, string? reference = null)
    {
        var actualReference = reference ?? _referenceGenerator.Generate(concreteNode.Data.TaskType);
        var prefix = reference is null ? $"{concreteNode.Data.TaskType.FullName()} " : "";
        if (sync)
        {
            var innerTypeNode = concreteNode.InnerEdge.Target;
            var innerIsTaskWrapper = CustomSymbolEqualityComparer.Default.Equals(innerTypeNode.Type.OriginalDefinition, _wellKnownTypes.Task1)
                                     || CustomSymbolEqualityComparer.Default.Equals(innerTypeNode.Type.OriginalDefinition, _wellKnownTypes.ValueTask1);
            if (!innerIsTaskWrapper && innerTypeNode.AsyncFunction is { AsyncReturnType: INamedTypeSymbol asyncReturnType })
            {
                var innerReference = _injectionNodeGenerator.Value.CallFunctionOrGenerateForInjectionNode(code, concreteNode.InnerEdge, sync: false, notAwaitOverride: true);
                WrapIntoTaskTypeFromAsyncFunctionCall(asyncReturnType, innerReference);
            }
            else
            {
                var innerReference = _injectionNodeGenerator.Value.CallFunctionOrGenerateForInjectionNode(code, concreteNode.InnerEdge, sync: sync);
                code.AppendLine(CustomSymbolEqualityComparer.Default.Equals(concreteNode.Data.TaskType.OriginalDefinition, _wellKnownTypes.ValueTask1)
                    ? $"{prefix}{actualReference} = new {concreteNode.Data.TaskType.FullName()}({_wellKnownTypes.Task.FullName()}.FromResult({innerReference}));"
                    : $"{prefix}{actualReference} = {_wellKnownTypes.Task.FullName()}.{nameof(Task.FromResult)}({innerReference});");
            }
        }
        else if (typeNode.AsyncFunction is { AsyncReturnType: INamedTypeSymbol asyncReturnType })
        {
            var innerReference = _injectionNodeGenerator.Value.CallFunctionOrGenerateForInjectionNode(code, concreteNode.InnerEdge, sync: sync);
            code.AppendLine($"await {_wellKnownTypes.Task.FullName()}.{nameof(Task.Yield)}();");
            WrapIntoTaskTypeFromAsyncFunctionCall(asyncReturnType, innerReference);
            // Todo async but no function
        }
        else
            throw new ArgumentException();
        return actualReference;

        void WrapIntoTaskTypeFromAsyncFunctionCall(INamedTypeSymbol asyncReturnType, string innerReference)
        {
            var innerIsValueTask = CustomSymbolEqualityComparer.Default.Equals(asyncReturnType.OriginalDefinition, _wellKnownTypes.ValueTask1);
            var outerIsValueTask = CustomSymbolEqualityComparer.Default.Equals(concreteNode.Data.TaskType.OriginalDefinition, _wellKnownTypes.ValueTask1);

            var assignedValue = (innerIsValueTask, outerIsValueTask) switch
            {
                (true, true) or (false, false) => innerReference,
                (true, false) => $"{innerReference}.{nameof(ValueTask<>.AsTask)}()",
                (false, true) => $"new {concreteNode.Data.TaskType.FullName()}({innerReference})"
            };
            
            code.AppendLine($"{prefix}{actualReference} = {assignedValue};");
        }
    }
}
