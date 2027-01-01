#nullable enable

using System;

namespace Trysac.UnityRenderProfiles
{
    /// <summary>Short names of URP asset fields, shared by the applier and the recorder.</summary>
    internal static class UrpFields
    {
        private const string Prefix = "urp.";

        /// <summary>Gets the serialized name of a URP asset field.</summary>
        internal static string Key(string field)
        {
            return field switch
            {
                "hdr" => "m_SupportsHDR",
                "render_scale" => "m_RenderScale",
                _ => field,
            };
        }

        /// <summary>Gets one spelling for a value name, so "urp.hdr" and "urp.m_SupportsHDR" are the same value.</summary>
        internal static string Canonical(string name)
        {
            return name.StartsWith(Prefix, StringComparison.Ordinal) ? Prefix + Key(name.Substring(Prefix.Length)) : name;
        }
    }
}
