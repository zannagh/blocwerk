namespace Blocwerk.Web;

/// <summary>
/// Marks a body property the endpoint refuses without (its own 400 <c>{ message }</c>) as required and non-null in the
/// OpenAPI description, so a generated client cannot leave it out. Unlike <c>[Required]</c> it adds no model validation:
/// the C# type stays nullable and the endpoint answers in its own words.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class OpenApiRequiredAttribute : Attribute
{
}
