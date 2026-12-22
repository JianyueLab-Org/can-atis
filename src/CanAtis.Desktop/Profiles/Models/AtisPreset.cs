// <copyright file="AtisPreset.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace CanAtis.Profiles.Models;

/// <summary>
/// Represents a preset configuration for an ATIS station.
/// </summary>
public class AtisPreset
{
    private static readonly string[] s_closingVariables = ["[CLOSING]", "$CLOSING", "[CLOSING:VOX]", "$CLOSING:VOX"];

    /// <summary>
    /// Gets or sets the unique identifier for the ATIS preset.
    /// </summary>
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Gets or sets the ordinal value for the ATIS preset, used for sorting and ordering purposes.
    /// </summary>
    public int? Ordinal { get; set; }

    /// <summary>
    /// Gets or sets the name of the ATIS preset.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the textual representation of airport conditions associated with the ATIS preset.
    /// </summary>
    public string? AirportConditions { get; set; }

    /// <summary>
    /// Gets or sets the English airport conditions associated with the ATIS preset when bilingual Chinese/English ATIS is enabled.
    /// </summary>
    public string? EnglishAirportConditions { get; set; }

    /// <summary>
    /// Gets or sets the NOTAMs (Notices to Airmen) associated with the ATIS preset.
    /// </summary>
    public string? Notams { get; set; }

    /// <summary>
    /// Gets or sets the English NOTAMs associated with the ATIS preset when bilingual Chinese/English ATIS is enabled.
    /// </summary>
    public string? EnglishNotams { get; set; }

    /// <summary>
    /// Gets or sets the template used for building the ATIS message.
    /// </summary>
    public string? Template { get; set; }

    /// <summary>
    /// Gets or sets the Chinese template used for building the Chinese half of a bilingual ATIS message.
    /// </summary>
    public string? ChineseTemplate { get; set; }

    /// <summary>
    /// Gets or sets the external generator configuration for ATIS data.
    /// </summary>
    public ExternalGenerator? ExternalGenerator { get; set; } = new();

    /// <summary>
    /// Gets or sets a value indicating whether the airport conditions data has been modified.
    /// </summary>
    [JsonIgnore]
    public bool IsAirportConditionsDirty { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the NOTAMs data has been modified.
    /// </summary>
    [JsonIgnore]
    public bool IsNotamsDirty { get; set; }

    /// <summary>
    /// Gets a value indicating whether the template contains any of the defined closing variables.
    /// </summary>
    [JsonIgnore]
    public bool HasClosingVariable => ContainsClosingVariable(Template);

    /// <summary>
    /// Gets or sets arbitrary text information associated with the ATIS preset.
    /// </summary>
    [JsonIgnore]
    public string? ArbitraryText { get; set; }

    /// <summary>
    /// Determines whether the specified template contains any of the defined closing variables.
    /// </summary>
    /// <param name="template">The template string to inspect.</param>
    /// <returns><c>true</c> if the template contains a closing variable; otherwise, <c>false</c>.</returns>
    public static bool ContainsClosingVariable(string? template) =>
        template is not null && s_closingVariables.Any(n => template.Contains(n));

    /// <inheritdoc/>
    public override string? ToString()
    {
        return Name;
    }

    /// <summary>
    /// Creates a copy of the current instance of the <see cref="AtisPreset"/> class.
    /// </summary>
    /// <returns>Returns a new <see cref="AtisPreset"/> object with the copied properties of the current instance.</returns>
    public AtisPreset Clone()
    {
        return new AtisPreset
        {
            Id = Guid.NewGuid(),
            Name = Name,
            AirportConditions = AirportConditions,
            EnglishAirportConditions = EnglishAirportConditions,
            Notams = Notams,
            EnglishNotams = EnglishNotams,
            Template = Template,
            ChineseTemplate = ChineseTemplate,
            ExternalGenerator = ExternalGenerator,
        };
    }
}
