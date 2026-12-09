using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using BtldMapEditor;
using OleData = System.Runtime.InteropServices.ComTypes.IDataObject;

internal static class ClipboardTransportChecks
{
    [DllImport("shell32.dll", ExactSpelling = true)]
    static extern int SHCreateDataObject(IntPtr folder, uint count, IntPtr children, IntPtr inner,
        ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out OleData data);

    [DllImport("ole32.dll", ExactSpelling = true)]
    static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    static void TransferFormat(OleData source, OleData destination, string format)
    {
        var request = new FORMATETC
        {
            cfFormat = unchecked((short)DataFormats.GetFormat(format).Id),
            dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = TYMED.TYMED_HGLOBAL
        };
        source.GetData(ref request, out var medium);
        try { destination.SetData(ref request, ref medium, true); }
        catch
        {
            ReleaseStgMedium(ref medium);
            throw;
        }
    }

    public static void Run()
    {
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static;
        var form = typeof(MainEditorForm);
        var create = form.GetMethod("CreateClipboardData", flags)!.CreateDelegate<Func<string, string, DataObject>>();
        var read = form.GetMethod("ReadClipboardPayload", flags)!.CreateDelegate<Func<System.Windows.Forms.IDataObject, string>>();
        string format = (string)form.GetField("ClipboardFormat", flags)!.GetRawConstantValue();
        const string payload = "unit\n测试部队", readable = "第 436 格的部队";

        // 把两种格式写入独立的原生 OLE 对象，以跨应用的格式回读，同时保留用户的剪贴板。
        var iid = typeof(OleData).GUID;
        Marshal.ThrowExceptionForHR(SHCreateDataObject(IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, ref iid, out var native));
        try
        {
            OleData source = create(payload, readable);
            TransferFormat(source, native, format);
            TransferFormat(source, native, DataFormats.UnicodeText);
            var received = new DataObject(native);
            if (read(received) != payload || received.GetText() != readable)
                throw new InvalidOperationException("格子数据与可读文字未完整回读。");
            var plain = new DataObject(DataFormats.UnicodeText, "普通文字");
            if (read(plain) != null) throw new InvalidOperationException("普通文字被识别为格子数据。");
        }
        finally { Marshal.ReleaseComObject(native); }
        Console.WriteLine("Windows OLE clipboard formats PASS: independent native data object, Unicode text and plain-text replacement.");
    }
}
