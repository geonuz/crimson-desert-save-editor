namespace CDSE.App.Preview;

// What several figures use at a time. A thing stays for as long as somebody holds it.
public sealed class Shelf
{
    private sealed class Kept(Lazy<IDisposable?> thing)
    {
        public Lazy<IDisposable?> Thing => thing;
        public int Holders { get; set; }
    }
    private readonly Dictionary<object, Kept> things = [];

    public int Count { get { lock (things) return things.Count; } }

    public sealed class Hold(Shelf shelf) : IDisposable
    {
        private readonly HashSet<object> keys = [];

        // Whoever asks first makes it; the others wait. null stands for something that does not exist.
        public T? Take<T>(object key, Func<T?> make) where T : class, IDisposable
        {
            Kept? kept;
            lock (shelf.things)
            {
                if (!shelf.things.TryGetValue(key, out kept)) shelf.things[key] = kept = new(new(make));
                if (keys.Add(key)) kept.Holders++;
            }
            return (T?)kept.Thing.Value;
        }

        public void Dispose()
        {
            lock (shelf.things)
            {
                foreach (object key in keys)
                    if (shelf.things[key] is var kept && --kept.Holders == 0)
                    {
                        shelf.things.Remove(key);
                        if (kept.Thing.IsValueCreated) kept.Thing.Value?.Dispose();
                    }
                keys.Clear();
            }
        }
    }
}
