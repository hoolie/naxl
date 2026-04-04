using System.Collections.Generic;

namespace Naxl.Generator;

public abstract record Tree<T>;

public record Leaf<T>(T Value) : Tree<T>;
public record Node<T>(T Value, IReadOnlyList<Tree<T>> Children): Tree<T>;

public static class TreeExtensions
{


    
}
