// ABOUTME: Centralizes repeated EF mapping primitives for UUID roots and bounded value collections.
// ABOUTME: Keeps JSONB limited to bounded metadata while PostgreSQL arrays store bounded string sets.

using System.Collections.ObjectModel;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Event.ControlPlane.Persistence.Configurations;

internal static class ConfigurationConventions
{
    public static readonly ValueConverter<Uri, string> UriConverter = new(
        value => value.AbsoluteUri,
        value => new Uri(value, UriKind.Absolute));

    public static readonly ValueConverter<Uri?, string?> NullableUriConverter = new(
        value => value == null ? null : value.AbsoluteUri,
        value => value == null ? null : new Uri(value, UriKind.Absolute));

    public static readonly ValueConverter<IReadOnlyDictionary<string, string>, string> MetadataConverter = new(
        value => SerializeMetadata(value),
        value => DeserializeMetadata(value));

    public static readonly ValueComparer<IReadOnlyDictionary<string, string>> MetadataComparer = new(
        (left, right) => MetadataEquals(left, right),
        value => MetadataHashCode(value),
        value => new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(value)));

    public static readonly ValueConverter<ReadOnlyCollection<string>, string[]> StringSetConverter = new(
        value => value.ToArray(),
        value => Array.AsReadOnly(value));

    public static readonly ValueComparer<ReadOnlyCollection<string>> StringSetComparer = new(
        (left, right) => left != null && right != null && left.SequenceEqual(right),
        value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
        value => Array.AsReadOnly(value.ToArray()));

    public static void ConfigureRoot<TEntity>(
        this EntityTypeBuilder<TEntity> builder,
        string tableName)
        where TEntity : class
    {
        builder.ToTable(tableName);
        builder.HasKey("Id");
        builder.Property<Guid>("Id").ValueGeneratedNever();
        builder.Property<uint>("xmin").IsRowVersion();
    }

    public static PropertyBuilder<IReadOnlyDictionary<string, string>> ConfigureMetadata(
        this PropertyBuilder<IReadOnlyDictionary<string, string>> property)
    {
        property.HasConversion(MetadataConverter).HasColumnType("jsonb");
        property.Metadata.SetValueComparer(MetadataComparer);
        return property;
    }

    public static PropertyBuilder<ReadOnlyCollection<string>> ConfigureStringSet(
        this PropertyBuilder<ReadOnlyCollection<string>> property)
    {
        property.HasConversion(StringSetConverter).HasColumnType("text[]");
        property.Metadata.SetValueComparer(StringSetComparer);
        return property;
    }

    public static PropertyBuilder<ReadOnlyCollection<TEnum>> ConfigureEnumSet<TEnum>(
        this PropertyBuilder<ReadOnlyCollection<TEnum>> property)
        where TEnum : struct, Enum
    {
        var converter = new ValueConverter<ReadOnlyCollection<TEnum>, string[]>(
            value => SerializeEnumSet(value),
            value => DeserializeEnumSet<TEnum>(value));
        var comparer = new ValueComparer<ReadOnlyCollection<TEnum>>(
            (left, right) => left != null && right != null && left.SequenceEqual(right),
            value => value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
            value => Array.AsReadOnly(value.ToArray()));
        property.HasConversion(converter).HasColumnType("text[]");
        property.Metadata.SetValueComparer(comparer);
        return property;
    }

    private static string SerializeMetadata(IReadOnlyDictionary<string, string> value) =>
        JsonSerializer.Serialize(value);

    private static IReadOnlyDictionary<string, string> DeserializeMetadata(string value) =>
        new ReadOnlyDictionary<string, string>(
            JsonSerializer.Deserialize<Dictionary<string, string>>(value)
            ?? new Dictionary<string, string>());

    private static bool MetadataEquals(
        IReadOnlyDictionary<string, string>? left,
        IReadOnlyDictionary<string, string>? right) =>
        ReferenceEquals(left, right)
        || (left is not null
            && right is not null
            && left.Count == right.Count
            && left.All(pair => right.TryGetValue(pair.Key, out var value) && value == pair.Value));

    private static int MetadataHashCode(IReadOnlyDictionary<string, string> value) =>
        value.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Aggregate(0, (hash, pair) => HashCode.Combine(hash, pair.Key, pair.Value));

    private static string[] SerializeEnumSet<TEnum>(ReadOnlyCollection<TEnum> value)
        where TEnum : struct, Enum =>
        value.Select(item => item.ToString()).ToArray();

    private static ReadOnlyCollection<TEnum> DeserializeEnumSet<TEnum>(string[] value)
        where TEnum : struct, Enum =>
        Array.AsReadOnly(value.Select(Enum.Parse<TEnum>).ToArray());
}
