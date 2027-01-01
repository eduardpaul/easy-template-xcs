using System.Globalization;
using Easy.Template.XCS.Utils;

namespace Easy.Template.XCS.Compilation;

/// <summary>
/// The values the current data path leads through: the data itself, then the value of each part. They are kept while
/// the path stays inside them, so that the tags of a loop do not look up the list and the item again and again.
/// </summary>
internal sealed class ScopeChain
{
    private readonly List<Scope> scopes;

    public ScopeChain(object? data)
    {
        scopes = new List<Scope> { new(data) };
    }

    /// <summary>
    /// Find the last part of the path in the innermost scope that has it. Returns null if there is none.
    /// </summary>
    public object? Find(IReadOnlyList<string> path)
    {
        // enter the scopes that are new on the path
        var last = path.Count - 1;
        while (scopes.Count <= last && scopes[scopes.Count - 1].TryGetMember(path[scopes.Count - 1], out var scope))
            scopes.Add(new Scope(scope));

        for (var i = Math.Min(last, scopes.Count - 1); i >= 0; i--)
        {
            if (scopes[i].TryGetMember(path[last], out var result))
                return result;
        }
        return null;
    }

    /// <summary>
    /// Forget the scopes that lie deeper than a path of the specified length.
    /// </summary>
    public void Leave(int pathLength)
    {
        if (scopes.Count > pathLength + 1)
            scopes.RemoveRange(pathLength + 1, scopes.Count - pathLength - 1);
    }

    private sealed class Scope
    {
        private readonly object? value;
        private readonly bool isSequentialAccess;
        private IReadOnlyList<object?>? items;

        public Scope(object? value)
        {
            this.value = value;
            isSequentialAccess = TemplateData.IsSequentialAccess(value);
        }

        public bool TryGetMember(string key, out object? member)
        {
            // An item of a sequence can only be reached by walking there from its start (and a lazy one is evaluated
            // again each time), which is quadratic over a loop. So it is walked once.
            if (isSequentialAccess && int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index))
            {
                items ??= TemplateData.ToList(value);
                var exists = index >= 0 && index < items.Count;
                member = exists ? items[index] : null;
                return exists;
            }

            return TemplateData.TryGetMember(value, key, out member);
        }
    }
}
