using MrMeeseeks.DIE.InjectionGraph.Nodes;

namespace MrMeeseeks.DIE.InjectionGraph.Edges;

internal closed class ConcreteTargetingEdge(TypeNode source, IConcreteNode target, EdgeRegistry registry)
    : EdgeBase<TypeNode, IConcreteNode>(source, target, registry);

internal sealed class ConcreteSyncEdge(TypeNode source, IConcreteNode target, EdgeRegistry registry)
    : ConcreteTargetingEdge(source, target, registry);

internal sealed class ConcreteAsyncEdge(TypeNode source, IConcreteNode target, EdgeRegistry registry)
    : ConcreteTargetingEdge(source, target, registry);