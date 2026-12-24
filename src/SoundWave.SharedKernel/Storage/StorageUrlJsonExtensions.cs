using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace SoundWave.SharedKernel.Storage;

/// <summary>
/// Turns stored image paths into full URLs while the API writes its JSON responses.
/// </summary>
public static class StorageUrlJsonExtensions
{
    #region Constants

    /// <summary>
    /// Start of every public image storage key.
    /// </summary>
    private const string PublicImagePrefix = "public/images/";

    #endregion

    #region Public Methods

    /// <summary>
    /// Makes every string property named <c>*Url</c> output a full URL when it holds a public image storage key.
    /// The database and cache keep the bare key, so the storage host can change without a data migration.
    /// </summary>
    public static void WritePublicImageUrls(this JsonSerializerOptions options, Func<string, string> getPublicUrl)
    {
        options.TypeInfoResolver = (options.TypeInfoResolver ?? new DefaultJsonTypeInfoResolver())
            .WithAddedModifier(typeInfo =>
            {
                foreach (var property in typeInfo.Properties)
                {
                    if (property.PropertyType != typeof(string)
                        || !property.Name.EndsWith("url", StringComparison.OrdinalIgnoreCase)
                        || property.Get is not { } getValue)
                    {
                        continue;
                    }

                    property.Get = instance => getValue(instance) is string value
                        && value.StartsWith(PublicImagePrefix, StringComparison.OrdinalIgnoreCase)
                            ? getPublicUrl(value)
                            : getValue(instance);
                }
            });
    }

    #endregion
}
