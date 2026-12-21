namespace Flix;

internal static class M7MenuCatalogIdentity
{
    internal const int ExpectedConversionCells = 313;
    internal const int ExpectedUniqueCommands = 270;
    internal const int ExpectedSourceExtensions = 40;

    internal static readonly ContextMenuCatalog.EngineSnapshot VisibilityEngines = new(true, true, true);

    internal static (int PolicyCells, int UniqueCommands, int MenuSourceExtensions) Measure()
    {
        int policyCells = CountPolicyConversionCells(VisibilityEngines);
        var commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string extension, IEnumerable<string> formats)
        {
            foreach (string format in formats)
                commands.Add(extension + ">" + format);
        }
        foreach (var blueprint in ContextMenuNext.PlanImageMenus(VisibilityEngines))
            if (!blueprint.SharesCommandTree) Add(blueprint.Extension, blueprint.Formats);
        foreach (var blueprint in ContextMenuNext.PlanContentMenus(VisibilityEngines))
            if (!blueprint.SharesCommandTree) Add(blueprint.Extension, blueprint.Formats);
        foreach (var blueprint in ContextMenuNext.PlanMediaMenus(VisibilityEngines))
            Add(blueprint.Extension, blueprint.Formats);
        foreach (var blueprint in ContextMenuNext.PlanDocumentMenus(VisibilityEngines))
            if (!blueprint.SharesCommandTree) Add(blueprint.Extension, blueprint.Formats);
        int menuExtensions = ContextMenuNext.ImageExtensions.Count
            + ContextMenuNext.ContentExtensions.Count
            + ContextMenuNext.MediaExtensions.Count
            + ContextMenuNext.DocumentExtensions.Count;
        return (policyCells, commands.Count, menuExtensions);
    }

    internal static int CountPolicyConversionCells(ContextMenuCatalog.EngineSnapshot engines)
    {
        int total = 0;
        foreach (string ext in ContextMenuCatalog.SupportedSourceExtensions())
            total += ContextMenuCatalog.ForExtension(ext, engines).Length;
        return total;
    }

    internal static bool VisibilityEqualsMaximum(ContextMenuCatalog.EngineSnapshot detected)
    {
        foreach (string ext in ContextMenuCatalog.SupportedSourceExtensions())
        {
            string[] visible = ContextMenuCatalog.ForExtension(ext, VisibilityEngines).Select(e => e.TargetFormat).ToArray();
            if (detected.Pandoc && detected.Office && detected.Ffmpeg) continue;
            string[] runtime = ContextMenuCatalog.ForExtension(ext, detected).Select(e => e.TargetFormat).ToArray();
            if (runtime.Length > visible.Length) return false;
        }
        return true;
    }
}