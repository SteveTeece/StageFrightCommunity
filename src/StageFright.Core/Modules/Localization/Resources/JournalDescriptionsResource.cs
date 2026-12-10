namespace StageFright.Core.Modules.Localization.Resources;

/// <summary>
/// Marker type that locates <c>JournalDescriptionsResource.resx</c> via
/// <see cref="Microsoft.Extensions.Localization.IStringLocalizer{JournalDescriptionsResource}"/>.
/// Contains no members — the neutral (en-AU) <c>.resx</c> beside this file holds the default
/// descriptions the app writes on a journal entry and its GL lines when the user gives none,
/// keyed <c>JournalDescription_&lt;JournalType&gt;_&lt;Meaning&gt;</c> (issue #409). Like the
/// system account names, these are stored data: a description is resolved once, in the language
/// in use when the entry is posted, and keeps that wording afterwards.
/// </summary>
public class JournalDescriptionsResource
{
}
