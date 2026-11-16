using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using OrderOrange.ApiServer.Data;
using OrderOrange.ApiServer.Models;

namespace OrderOrange.ApiServer.Services.StoreExport;

/// <summary>
/// Reads everything ONE store owns out of the database and hands it to a sink, table by
/// table. Built to be a quiet neighbour to the tills (Majed 2026-11-15: "make sure it will
/// not make issues on server load", "make it paging"):
///   • every table is read in PAGES of a few hundred rows, by primary key (keyset paging —
///     each page is one short indexed query, never a scan and never a long-held lock);
///   • nothing is tracked and nothing but the current page is in memory;
///   • a short pause follows every page, so the copy never monopolises the database.
/// The SQL table list is not written by hand: it is every entity that carries a RestaurantId,
/// plus the entities that hang off those (order lines, purchase lines, …), so a table added
/// next month is in the backup without anyone remembering to add it.
/// The product catalog, opening hours, promotions, surveys, waste, warehouses and loyalty
/// live in MongoDB; those collections are listed in <see cref="Documents"/> and paged by _id.
/// </summary>
public sealed class StoreDataExporter(AppDbContext db, IMongoDatabase mongo)
{
    public const int PageSize = 500;        // rows per query
    private const int ParentBatch = 200;    // parent ids per child query
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(25);

    /// <summary>Bookkeeping, search indexes, device keys and the bulky photo tables: not the store's records.</summary>
    private static readonly HashSet<Type> Skipped =
    [
        typeof(User), typeof(DriverProfile), typeof(Address), typeof(Cuisine), typeof(SavedCard),
        typeof(FavoriteRestaurant), typeof(PushSubscriptionRow), typeof(TeamPresence), typeof(RestaurantWord),
        typeof(StoreVisit), typeof(SearchLog), typeof(RestaurantPhoto), typeof(MenuItemPhoto),
        // The catalog and the opening hours moved to MongoDB; their SQL tables are a stale first copy.
        typeof(MenuCategory), typeof(MenuItem), typeof(RestaurantHours),
    ];

    /// <summary>The store's MongoDB collections: sheet name, collection, document type, the field holding the store id.</summary>
    private static readonly (string Table, string Collection, Type Doc, string StoreField, bool Lead)[] Documents =
    [
        ("MenuCategory", CollectionNames.MenuCategories, typeof(MenuCategoryDoc), "RestaurantId", true),
        ("MenuItem", CollectionNames.MenuItems, typeof(MenuItemDoc), "RestaurantId", true),
        ("OpeningHours", CollectionNames.RestaurantHours, typeof(RestaurantHoursDoc), "RestaurantId", false),
        ("Promotion", CollectionNames.StorePromotions, typeof(PromotionDoc), "RestaurantId", false),
        ("Survey", CollectionNames.Surveys, typeof(SurveyDoc), "RestaurantId", false),
        ("SurveyResponse", CollectionNames.SurveyResponses, typeof(SurveyResponseDoc), "RestaurantId", false),
        ("WasteLog", "wasteLog", typeof(Services.WasteDoc), "StoreId", false),
        ("Warehouse", "warehouses", typeof(Services.WarehouseDoc), "StoreId", false),
        ("WarehouseStock", "warehouseStock", typeof(Services.WarehouseStockDoc), "StoreId", false),
        ("WarehouseTransfer", "warehouseTransfers", typeof(Services.TransferDoc), "StoreId", false),
        ("LoyaltyMember", "loyaltyMembers", typeof(Services.LoyaltyMemberDoc), "StoreId", false),
        ("LoyaltyEvent", "loyaltyEvents", typeof(Services.LoyaltyEventDoc), "StoreId", false),
    ];

    /// <summary>Secrets never leave; embedded pictures would only bloat the file.</summary>
    private static readonly Regex HiddenColumn = new(
        "password|secret|token|hash|apikey|privatekey|photodata|photothumb|^data$|(photo|image|logo|cover|avatar|signature).*data",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The order the first sheets come in; everything else follows alphabetically.</summary>
    private static readonly Type[] Lead =
    [
        typeof(Restaurant), typeof(StoreCustomer), typeof(Order), typeof(OrderItem), typeof(OrderEvent),
    ];

    private readonly Dictionary<int, (string Name, string Phone)> _people = [];

    private sealed class Plan
    {
        public required IEntityType Type;
        public required string Name;
        public IProperty? Scope;            // the column equal to the store id (roots)
        public Plan? Parent;                // …or the parent this table hangs off
        public IProperty? ParentFk;
        public IProperty? Key;              // single int key → keyset paging
        public List<IProperty> Columns = [];
        public List<(IProperty Fk, string Label)> People = [];
        public bool KeepIds;
        public List<int> Ids = [];
    }

    private sealed class Box<TValue> { public TValue Value { get; set; } = default!; }

    /// <summary>Copies the store's data into <paramref name="sink"/>; returns rows per table.</summary>
    public async Task<Dictionary<string, long>> ExportAsync(
        int storeId, IExportSink sink, Action<string, long> progress, CancellationToken ct)
    {
        var counts = new Dictionary<string, long>();
        long total = 0;
        var plans = BuildPlans();

        // The catalog first, then the store's records, and the store's own details LAST, on a
        // sheet called "Partner" (Majed 2026-11-16: "this is partner and last sheet").
        foreach (var doc in Documents.Where(d => d.Lead))
            total = await CopyCollectionAsync(doc.Table, doc.Collection, doc.Doc, doc.StoreField, storeId, sink, progress, counts, total, ct);
        foreach (var plan in plans.Where(p => p.Type.ClrType != typeof(Restaurant)))
            total = await CopyTableAsync(plan, storeId, sink, progress, counts, total, ct);
        foreach (var doc in Documents.Where(d => !d.Lead))
            total = await CopyCollectionAsync(doc.Table, doc.Collection, doc.Doc, doc.StoreField, storeId, sink, progress, counts, total, ct);
        foreach (var plan in plans.Where(p => p.Type.ClrType == typeof(Restaurant)))
            total = await CopyTableAsync(plan, storeId, sink, progress, counts, total, ct);
        return counts;
    }

    private async Task<long> CopyTableAsync(Plan plan, int storeId, IExportSink sink, Action<string, long> progress,
        Dictionary<string, long> counts, long total, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var columns = plan.Columns.Select(p => new ExportColumn(p.Name, TypeOf(p.ClrType))).ToList();
        foreach (var (_, label) in plan.People)
        {
            columns.Add(new ExportColumn(label + "Name", ExportType.Text));
            columns.Add(new ExportColumn(label + "Phone", ExportType.Text));
        }

        sink.BeginTable(plan.Name, columns);
        long rows = 0;
        var method = typeof(StoreDataExporter)
            .GetMethod(nameof(PagesAsync), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(plan.Type.ClrType);
        var pages = (IAsyncEnumerable<List<object>>)method.Invoke(this, [plan, storeId, ct])!;
        await foreach (var page in pages.WithCancellation(ct))
        {
            var people = await PeopleAsync(plan, page, ct);
            foreach (var entity in page)
            {
                var values = new object?[columns.Count];
                var i = 0;
                foreach (var p in plan.Columns) values[i++] = Normalise(p.GetGetter().GetClrValue(entity));
                foreach (var (fk, _) in plan.People)
                {
                    var id = fk.GetGetter().GetClrValue(entity) as int?;
                    var known = id is { } uid && people.TryGetValue(uid, out var person) ? person : default;
                    values[i++] = known.Name;
                    values[i++] = known.Phone;
                }
                sink.WriteRow(values);
                if (plan.KeepIds && plan.Key!.GetGetter().GetClrValue(entity) is int key) plan.Ids.Add(key);
            }
            rows += page.Count;
            total += page.Count;
            progress(plan.Name, total);
            await Task.Delay(Pause, ct);   // let the tills through between pages
        }
        sink.EndTable();
        counts[plan.Name] = rows;
        return total;
    }

    // ---------- MongoDB collections ----------

    private Task<long> CopyCollectionAsync(string table, string collection, Type doc, string storeField, int storeId,
        IExportSink sink, Action<string, long> progress, Dictionary<string, long> counts, long total, CancellationToken ct) =>
        (Task<long>)typeof(StoreDataExporter)
            .GetMethod(nameof(CopyDocumentsAsync), BindingFlags.NonPublic | BindingFlags.Instance)!
            .MakeGenericMethod(doc)
            .Invoke(this, [table, collection, storeField, storeId, sink, progress, counts, total, ct])!;

    /// <summary>One collection, this store's documents only, a page at a time in _id order.</summary>
    private async Task<long> CopyDocumentsAsync<TDoc>(string table, string collection, string storeField, int storeId,
        IExportSink sink, Action<string, long> progress, Dictionary<string, long> counts, long total, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var props = typeof(TDoc).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<BsonIgnoreAttribute>() is null
                        && p.PropertyType != typeof(byte[]) && !HiddenColumn.IsMatch(p.Name))
            .OrderBy(p => p.MetadataToken).ToList();
        var idProp = typeof(TDoc).GetProperties().FirstOrDefault(p => p.GetCustomAttribute<BsonIdAttribute>() is not null)
                     ?? typeof(TDoc).GetProperty("Id");

        sink.BeginTable(table, props.Select(p => new ExportColumn(p.Name, TypeOf(p.PropertyType))).ToList());
        long rows = 0;
        var docs = mongo.GetCollection<TDoc>(collection);
        // The store id is the document's own _id in a one-per-store collection.
        var storeKey = idProp is not null && idProp.Name == storeField ? "_id" : storeField;
        var mine = Builders<TDoc>.Filter.Eq(storeKey, storeId);
        BsonValue? last = null;
        while (true)
        {
            var filter = last is null ? mine : mine & Builders<TDoc>.Filter.Gt("_id", last);
            var page = await docs.Find(filter).Sort(Builders<TDoc>.Sort.Ascending("_id")).Limit(PageSize).ToListAsync(ct);
            if (page.Count == 0) break;
            foreach (var d in page)
            {
                var values = new object?[props.Count];
                for (var i = 0; i < props.Count; i++) values[i] = Normalise(props[i].GetValue(d));
                sink.WriteRow(values);
            }
            rows += page.Count;
            total += page.Count;
            progress(table, total);
            if (page.Count < PageSize || idProp is null) break;
            last = BsonValue.Create(idProp.GetValue(page[^1]));
            await Task.Delay(Pause, ct);
        }
        sink.EndTable();
        counts[table] = rows;
        return total;
    }

    // ---------- what to copy ----------

    private List<Plan> BuildPlans()
    {
        var types = db.Model.GetEntityTypes()
            .Where(t => !t.IsOwned() && t.ClrType is { IsAbstract: false } && !Skipped.Contains(t.ClrType))
            .ToList();
        var plans = new Dictionary<IEntityType, Plan>();

        // The store's own row, then every table stamped with its id.
        foreach (var t in types)
        {
            var scope = t.ClrType == typeof(Restaurant)
                ? SingleIntKey(t)
                : t.FindProperty("RestaurantId") is { } rid && Unwrap(rid.ClrType) == typeof(int) && !rid.IsShadowProperty() ? rid : null;
            if (scope is null) continue;
            plans[t] = NewPlan(t, p => p.Scope = scope);
        }

        // Then whatever hangs off those: order lines off orders, purchase lines off purchases…
        for (var grew = true; grew;)
        {
            grew = false;
            foreach (var t in types.Where(t => !plans.ContainsKey(t)))
            {
                var link = t.GetForeignKeys()
                    .Where(f => f.Properties.Count == 1 && !f.Properties[0].IsShadowProperty()
                                && Unwrap(f.Properties[0].ClrType) == typeof(int)
                                && f.PrincipalEntityType.ClrType != typeof(Restaurant)
                                && plans.TryGetValue(f.PrincipalEntityType, out var parent) && parent.Key is not null
                                && f.PrincipalKey.Properties.Count == 1 && f.PrincipalKey.Properties[0] == parent.Key)
                    .OrderByDescending(f => f.IsRequired)
                    .FirstOrDefault();
                if (link is null) continue;
                var owner = plans[link.PrincipalEntityType];
                owner.KeepIds = true;
                plans[t] = NewPlan(t, p => { p.Parent = owner; p.ParentFk = link.Properties[0]; });
                grew = true;
            }
        }

        // Parents before children, the familiar tables first.
        var ordered = new List<Plan>();
        void Add(Plan p)
        {
            if (ordered.Contains(p)) return;
            if (p.Parent is not null) Add(p.Parent);
            ordered.Add(p);
        }
        foreach (var lead in Lead)
            if (plans.Values.FirstOrDefault(p => p.Type.ClrType == lead) is { } first) Add(first);
        foreach (var p in plans.Values.OrderBy(p => p.Name, StringComparer.Ordinal)) Add(p);
        return ordered;
    }

    private Plan NewPlan(IEntityType t, Action<Plan> scope)
    {
        // Every kind of store is a partner; "Restaurant" read wrong to a grocer or a pharmacy.
        var plan = new Plan { Type = t, Name = t.ClrType == typeof(Restaurant) ? "Partner" : t.ClrType.Name, Key = SingleIntKey(t) };
        scope(plan);
        var userType = db.Model.FindEntityType(typeof(User));
        // In the order the class declares them (Id, Number, …), not EF's alphabetical one.
        foreach (var p in t.GetProperties().Where(p => !p.IsShadowProperty()).OrderBy(p => p.PropertyInfo?.MetadataToken ?? int.MaxValue))
        {
            if (p.ClrType == typeof(byte[]) || HiddenColumn.IsMatch(p.Name)) continue;
            plan.Columns.Add(p);
        }
        // A bare user id means nothing in a spreadsheet: put the person's name and phone beside it.
        var taken = new HashSet<string>(plan.Columns.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var fk in t.GetForeignKeys().Where(f => f.PrincipalEntityType == userType && f.Properties.Count == 1))
        {
            var prop = fk.Properties[0];
            if (prop.IsShadowProperty() || Unwrap(prop.ClrType) != typeof(int)) continue;
            var label = prop.Name.EndsWith("Id", StringComparison.Ordinal) ? prop.Name[..^2] : prop.Name;
            if (taken.Contains(label + "Name") || taken.Contains(label + "Phone")) continue;
            taken.Add(label + "Name");
            taken.Add(label + "Phone");
            plan.People.Add((prop, label));
        }
        return plan;
    }

    private static IProperty? SingleIntKey(IEntityType t) =>
        t.FindPrimaryKey() is { Properties: [var only] } && only.ClrType == typeof(int) && !only.IsShadowProperty() ? only : null;

    private static Type Unwrap(Type t) => Nullable.GetUnderlyingType(t) ?? t;

    private static ExportType TypeOf(Type clr)
    {
        var t = Unwrap(clr);
        if (t.IsEnum) return ExportType.Text;
        if (t == typeof(int) || t == typeof(short) || t == typeof(byte)) return ExportType.Integer;
        if (t == typeof(long)) return ExportType.Long;
        if (t == typeof(decimal)) return ExportType.Decimal;
        if (t == typeof(double) || t == typeof(float)) return ExportType.Double;
        if (t == typeof(bool)) return ExportType.Bool;
        if (t == typeof(DateTime) || t == typeof(DateTimeOffset)) return ExportType.Date;
        return ExportType.Text;
    }

    /// <summary>Brings a property value down to what the sinks understand.</summary>
    private static object? Normalise(object? v)
    {
        switch (v)
        {
            case null: return null;
            case string s: return s.StartsWith("data:image", StringComparison.OrdinalIgnoreCase) ? "[image]" : s;
            // MongoDB hands dates back in UTC; the SQL side is already in the server's local time.
            case DateTime t: return t.Kind == DateTimeKind.Utc ? t.ToLocalTime() : t;
            case bool or int or long or decimal or double: return v;
            case short n: return (int)n;
            case byte n: return (int)n;
            case float f: return (double)f;
            case DateTimeOffset o: return o.LocalDateTime;
            case Enum e: return e.ToString();
            case DateOnly d: return d.ToString("yyyy-MM-dd");
            case TimeOnly t: return t.ToString("HH:mm:ss");
            case TimeSpan t: return t.ToString("c");
            case ObjectId id: return id.ToString();
            case Guid g: return g.ToString();
        }
        // A list of plain values reads best joined; anything nested goes in as JSON.
        if (v is IEnumerable list and not IDictionary)
        {
            var items = list.Cast<object?>().ToList();
            if (items.All(IsPlain)) return string.Join(", ", items.Select(i => i is ObjectId oid ? oid.ToString() : Convert.ToString(i, System.Globalization.CultureInfo.InvariantCulture)));
        }
        if (v.GetType().IsPrimitive) return Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        try { return System.Text.Json.JsonSerializer.Serialize(v, JsonText); }
        catch { return v.ToString(); }
    }

    private static bool IsPlain(object? v) =>
        v is null or string or bool or decimal or Enum or ObjectId or Guid || v.GetType().IsPrimitive;

    private static readonly System.Text.Json.JsonSerializerOptions JsonText = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,   // keep Arabic readable
    };

    // ---------- reading, a page at a time ----------

    private async IAsyncEnumerable<List<object>> PagesAsync<T>(
        Plan plan, int storeId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct) where T : class
    {
        var set = db.Set<T>().AsNoTracking();
        var e = Expression.Parameter(typeof(T), "e");

        if (plan.Scope is not null)
        {
            var mine = set.Where(Expression.Lambda<Func<T, bool>>(
                Expression.Equal(Member(e, plan.Scope), Held(storeId, plan.Scope.ClrType)), e));
            await foreach (var page in KeysetAsync(mine, plan, e, ct)) yield return page;
            yield break;
        }

        // A child table: walk the parent's ids in batches, and page inside each batch.
        var parents = plan.Parent!.Ids;
        var nullable = plan.ParentFk!.ClrType == typeof(int?);
        for (var at = 0; at < parents.Count; at += ParentBatch)
        {
            var slice = parents.GetRange(at, Math.Min(ParentBatch, parents.Count - at));
            Expression list = nullable
                ? Expression.Property(Expression.Constant(new Box<List<int?>> { Value = slice.Select(i => (int?)i).ToList() }), "Value")
                : Expression.Property(Expression.Constant(new Box<List<int>> { Value = slice }), "Value");
            var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [plan.ParentFk.ClrType], list, Member(e, plan.ParentFk));
            var mine = set.Where(Expression.Lambda<Func<T, bool>>(contains, e));
            await foreach (var page in KeysetAsync(mine, plan, e, ct)) yield return page;
        }
    }

    /// <summary>
    /// WHERE key &gt; last ORDER BY key TOP n, again and again. The values ride in closures,
    /// so SQL Server sees one parameterised statement per table instead of a new one per page.
    /// </summary>
    private static async IAsyncEnumerable<List<object>> KeysetAsync<T>(
        IQueryable<T> mine, Plan plan, ParameterExpression e,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct) where T : class
    {
        if (plan.Key is null)
        {
            // No single integer key (a small link table): one read, still untracked.
            var all = await mine.ToListAsync(ct);
            if (all.Count > 0) yield return all.Cast<object>().ToList();
            yield break;
        }

        var key = Expression.Lambda<Func<T, int>>(Member(e, plan.Key), e);
        var getter = plan.Key.GetGetter();
        var last = new Box<int> { Value = int.MinValue };
        var after = Expression.Lambda<Func<T, bool>>(
            Expression.GreaterThan(Member(e, plan.Key), Expression.Property(Expression.Constant(last), "Value")), e);
        while (true)
        {
            var page = await mine.Where(after).OrderBy(key).Take(PageSize).ToListAsync(ct);
            if (page.Count == 0) yield break;
            last.Value = (int)getter.GetClrValue(page[^1])!;
            yield return page.Cast<object>().ToList();
            if (page.Count < PageSize) yield break;
        }
    }

    private static Expression Member(ParameterExpression e, IProperty p) =>
        p.PropertyInfo is { } info ? Expression.Property(e, info) : Expression.Field(e, p.FieldInfo!);

    /// <summary>A value EF sends as a parameter (a closure member), typed like the column.</summary>
    private static Expression Held(int value, Type columnType) =>
        columnType == typeof(int?)
            ? Expression.Property(Expression.Constant(new Box<int?> { Value = value }), "Value")
            : Expression.Property(Expression.Constant(new Box<int> { Value = value }), "Value");

    /// <summary>Names and phones for the user ids on this page, fetched once per page.</summary>
    private async Task<Dictionary<int, (string Name, string Phone)>> PeopleAsync(Plan plan, List<object> page, CancellationToken ct)
    {
        if (plan.People.Count == 0) return _people;
        if (_people.Count > 50_000) _people.Clear();   // a bound, not a cache policy
        var wanted = new HashSet<int>();
        foreach (var entity in page)
            foreach (var (fk, _) in plan.People)
                if (fk.GetGetter().GetClrValue(entity) is int id && !_people.ContainsKey(id)) wanted.Add(id);
        if (wanted.Count == 0) return _people;

        var ids = wanted.ToList();
        var found = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.Phone }).ToListAsync(ct);
        foreach (var u in found) _people[u.Id] = (u.FullName ?? "", u.Phone ?? "");
        return _people;
    }
}
