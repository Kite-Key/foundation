using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KiteKey.EntityFrameworkCore;

/// <summary>Property mapping conventions shared by Kite &amp; Key applications.</summary>
public static class PropertyBuilderExtensions
{
	/// <summary>The column length <c>HasEnumConversion</c> uses when none is given.</summary>
	public const int DefaultEnumMaxLength = 40;

	/// <summary>
	/// Stores an enum as its member name instead of its number, so reordering or inserting members
	/// never changes what existing rows mean.
	/// </summary>
	/// <typeparam name="TEnum">The enum type.</typeparam>
	/// <param name="builder">The property being configured.</param>
	/// <param name="maxLength">The column length, or <c>null</c> for an unbounded column.</param>
	/// <returns>The same builder, for chaining.</returns>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="maxLength"/> is zero or negative, or cannot hold the longest member name.
	/// </exception>
	public static PropertyBuilder<TEnum> HasEnumConversion<TEnum>(this PropertyBuilder<TEnum> builder, int? maxLength = DefaultEnumMaxLength)
		where TEnum : struct, Enum
		=> StoreAsName<TEnum, TEnum>(builder, maxLength);

	/// <inheritdoc cref="HasEnumConversion{TEnum}(PropertyBuilder{TEnum}, int?)"/>
	public static PropertyBuilder<TEnum?> HasEnumConversion<TEnum>(this PropertyBuilder<TEnum?> builder, int? maxLength = DefaultEnumMaxLength)
		where TEnum : struct, Enum
		=> StoreAsName<TEnum, TEnum?>(builder, maxLength);

	private static PropertyBuilder<TProperty> StoreAsName<TEnum, TProperty>(PropertyBuilder<TProperty> builder, int? maxLength)
		where TEnum : struct, Enum
	{
		ArgumentNullException.ThrowIfNull(builder);
		if (maxLength is not { } length)
		{
			return builder.HasConversion<string>();
		}

		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(length, nameof(maxLength));
		var longest = Enum.GetNames<TEnum>().Select(name => name.Length).DefaultIfEmpty().Max();
		if (length < longest)
		{
			throw new ArgumentOutOfRangeException(
				nameof(maxLength),
				length,
				$"{typeof(TEnum).Name} has a member name of {longest} characters, which does not fit in {length}.");
		}

		return builder.HasConversion<string>().HasMaxLength(length);
	}
}
