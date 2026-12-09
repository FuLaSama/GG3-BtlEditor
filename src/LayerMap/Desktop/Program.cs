using System.Drawing.Imaging;
using System.Text.Json;
using LayerMap.Core;

namespace LayerMap.Desktop;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 0 || args is ["--project", _])
        {
            ApplicationConfiguration.Initialize();
            Application.Run(new ImportForm(args.Length == 2 ? args[1] : null));
            return 0;
        }
        try
        {
            var utf8 = new System.Text.UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            if (args.Length is 3 or 4 && args[0] == "--generate")
            {
                var project = MapProject.Load(args[1]);
                var map = MapGenerator.Generate(project, new CliProgress());
                MapGenerator.Save(map, args[2]);
                if (args.Length == 4)
                {
                    using var preview = MapPreview.RenderFile(args[2]);
                    preview.Save(args[3], ImageFormat.Png);
                }
                string format = map.Document.Context.WideProvinceIndices ? BtlCore.Fb.WideMapBtl.Identifier : "BTL";
                Console.WriteLine(JsonSerializer.Serialize(new { map.Columns, map.Rows, Format = format, map.Counts }));
                return 0;
            }
            if (args is ["--preview", var source, var dest])
            {
                using var preview = MapPreview.RenderFile(source);
                preview.Save(dest, ImageFormat.Png);
                return 0;
            }
            Console.Error.WriteLine("BtlLayerMap --generate project.json map.btl [preview.png]");
            Console.Error.WriteLine("BtlLayerMap --project project.json | --preview map.btl preview.png");
            return 2;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

    sealed class CliProgress : IProgress<string>
    {
        public void Report(string value) => Console.Error.WriteLine(value);
    }
}
