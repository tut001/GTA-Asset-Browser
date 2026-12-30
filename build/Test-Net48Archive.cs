// Run the real .NET Framework executable's smoke tests with CLR arguments,
// avoiding Windows PowerShell's PSObject wrappers in MethodInfo.Invoke.
using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

public static class Net48ArchiveSmoke {
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
    static MethodInfo Method(Assembly assembly, string type, string name) {
        return assembly.GetType("ThorAssetLibrary." + type, true).GetMethod(name, Flags);
    }
    static void Check(bool condition, string message) {
        if (!condition) throw new InvalidOperationException(message);
    }
    static byte[] Chunk(uint type, byte[] payload) {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream)) {
            writer.Write(type); writer.Write(payload.Length); writer.Write(0x1803ffffu); writer.Write(payload);
            return stream.ToArray();
        }
    }
    public static void Run(string exe) {
        Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(exe));
        byte[] bytes = Encoding.ASCII.GetBytes("abc");
        const string expected = "BA-78-16-BF-8F-01-CF-EA-41-41-40-DE-5D-AE-22-23-B0-03-61-A3-96-17-7A-9C-B4-10-FF-61-F2-00-15-AD";
        using (var hash = (HashAlgorithm)Method(assembly, "AssetFingerprint", "Create").Invoke(null, null)) {
            Check(hash.GetType().Name == "SHA256CryptoServiceProvider", "Unexpected Windows fingerprint provider");
            for (int i = 0; i < 256; i++) {
                hash.Initialize(); Check(BitConverter.ToString(hash.ComputeHash(bytes)) == expected, "Digest mismatch");
                hash.Initialize(); hash.TransformBlock(bytes, 0, 1, bytes, 0); hash.TransformFinalBlock(bytes, 1, 2);
                Check(BitConverter.ToString(hash.Hash) == expected, "Streaming digest mismatch");
            }
        }
        string root = Path.Combine(Path.GetTempPath(), "gab-net48-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            var native = new byte[100];
            Array.Copy(BitConverter.GetBytes(9u), 0, native, 0, 4);
            Array.Copy(Encoding.ASCII.GetBytes("road"), 0, native, 8, 4);
            Array.Copy(BitConverter.GetBytes(0x31545844u), 0, native, 76, 4);
            native[80]=4; native[82]=4; native[84]=16; native[85]=1; native[86]=4;
            native[87]=8; native[88]=8; native[93]=248;
            byte[] entry = Chunk(0x15, Chunk(1, native));
            var entries = new byte[entry.Length*3];
            for (int i=0;i<3;i++) Array.Copy(entry,0,entries,i*entry.Length,entry.Length);
            byte[] txd = Chunk(0x16, entries);
            string img = Path.Combine(root, "sample.img");
            using (var file = File.Open(img, FileMode.CreateNew))
            using (var writer = new BinaryWriter(file)) {
                file.SetLength(4096);
                writer.Write(Encoding.ASCII.GetBytes("VER2")); writer.Write(1u);
                writer.Write(1u); writer.Write((ushort)1); writer.Write((ushort)0);
                var name = new byte[24]; Array.Copy(Encoding.ASCII.GetBytes("road.txd"),name,8);
                writer.Write(name); file.Position=2048; writer.Write(txd);
            }
            var token = CancellationToken.None;
            string stamp = (string)Method(assembly, "ArchiveBrowseCache", "Fingerprint").Invoke(null, new object[]{img,true,token});
            Check(stamp.Length==64, "Invalid source fingerprint");
            string dest = Path.Combine(root,"catalog");
            Action<string,int,int> progress = delegate(string label,int n,int total) {};
            object result = Method(assembly,"GtaImport","Generate").Invoke(null,new object[]{img,dest,token,progress,null,true,true,true});
            Type resultType=result.GetType();
            Check((int)resultType.GetField("Textures").GetValue(result)==3 && (int)resultType.GetField("Dictionaries").GetValue(result)==1,"Native direct archive import failed");
            Check(File.Exists(Path.Combine(dest,"Direct archive catalog.v1")),"Catalog missing");
            Check(Directory.GetFiles(dest,"*.png",SearchOption.AllDirectories).Length==0,"Unexpected bulk extraction");
            Console.WriteLine("PASS .NET Framework SHA-256 provider and direct IMG mount");
        } finally { Directory.Delete(root,true); }
        Exception uiError = null;
        var ui = new Thread(delegate() {
            try { Method(assembly,"DropdownTrigger","SmokeTest").Invoke(null,null); }
            catch(Exception e) { uiError=e; }
        });
        ui.SetApartmentState(ApartmentState.STA);
        ui.IsBackground=true;
        ui.Start();
        Check(ui.Join(TimeSpan.FromSeconds(60)), "WinForms smoke test timed out");
        if(uiError!=null) throw new InvalidOperationException("WinForms dropdown smoke test failed",uiError);
        Console.WriteLine("PASS WinForms reusable dropdown lifecycle and visibility labels");
    }
}
