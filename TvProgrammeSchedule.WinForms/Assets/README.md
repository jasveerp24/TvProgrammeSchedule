# ChannelGuru icon assets

The `Icons` directory contains the supplied ChannelGuru PNG icon variants and small eye / eye-off icons for the password toggle. Existing icons are used in multiple sizes and theme colours.

`IconAssets.cs` looks them up as embedded resources using the key `iconName-colour`. Do not store absolute Windows file paths in forms. The WinForms `.csproj` embeds PNGs under the logical prefix `TvProgrammeSchedule.WinForms.Assets.Icons`.

Add new icon pairs with consistent names and matching theme colours, then call `Ui.SmallIcon(name, colour, size)` from the form.
