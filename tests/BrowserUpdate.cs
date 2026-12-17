// Compile as a .NET Framework console application, then pass bin/Slendy.exe and optionally --live.
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;

class BrowserUpdateTests
{
    static void Main(string[] args)
    {
        var type = Assembly.LoadFrom(args[0]).GetType("BrowserRelease", true);
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var compare = type.GetMethod("NewerVersion", flags);
        foreach (var tag in new[] { "v0.5.0", "v0.6.2", "v0.6.10" })
        {
            string json = "{\"tag_name\":\"" + tag + "\",\"draft\":false,\"prerelease\":false}";
            var result = compare.Invoke(null, new object[] { json, new Version("0.6.2.0") });
            if (Convert.ToString(result) != (tag == "v0.6.10" ? "0.6.10" : "")) throw new Exception(tag);
        }
        string options=(string)type.GetMethod("Arguments",flags).Invoke(null,new object[]{"QAStudio123"});
        if(!options.Contains("/SILENT ") || !options.Contains("/NORESTART ") ||
           !options.Contains("/NOCLOSEAPPLICATIONS ") || !options.EndsWith("/SLENDYUPDATE=QAStudio123"))
            throw new Exception("Unsafe unattended options");
        foreach(var json in new[]{@"{""tag_name"":""v9.0.0"",""draft"":true,""prerelease"":false}",
            @"{""tag_name"":""v9.0.0"",""draft"":false,""prerelease"":true}"}){
            try{compare.Invoke(null,new object[]{json,new Version("0.6.3")});throw new Exception("Unstable update");}
            catch(TargetInvocationException ex){if(!(ex.InnerException is InvalidDataException))throw;}
        }
        const string line = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD  Slendy-Setup.exe";
        foreach (var manifest in new[] { line, line + "x", "0" + line.Substring(1), line + "\r\n" + line })
        using (var stream = new MemoryStream(new byte[] { 97, 98, 99 }))
        {
            bool accepted = true;
            try { type.GetMethod("Verify", flags).Invoke(null, new object[] { manifest, stream }); }
            catch (TargetInvocationException e)
            {
                if (!(e.InnerException is InvalidDataException)) throw;
                accepted = false;
            }
            if (accepted != (manifest == line)) throw new Exception("Manifest validation");
        }
        if (Array.IndexOf(args, "--live") >= 0)
        {
            var query = (Task<Version>)type.GetMethod("Check", flags).Invoke(null, new object[] { new Version("0.0.0") });
            var latest = query.GetAwaiter().GetResult();
            string file = Path.GetTempFileName();
            try
            {
                var download = (Task<FileStream>)type.GetMethod("Download", flags).Invoke(null, new object[] { latest, file });
                using (var stream = download.GetAwaiter().GetResult())
                    Console.WriteLine("Verified release {0} ({1} bytes)", latest, stream.Length);
            }
            finally { File.Delete(file); }
        }
        Console.WriteLine("Browser update checks passed");
    }
}
