using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

internal static class SandboxWebhookTokenStore
{
    internal static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PVHSAUDE","AsaasSandbox","webhook-receiver.token");

    internal static string? ReadAndValidate(string path, string? apiKey = null)
    {
        if (!File.Exists(path)) return null;
        var token = File.ReadAllText(path,Encoding.UTF8).Trim();
        return SandboxWebhookPolicy.ValidToken(token,apiKey) ? token : null;
    }

    // Only explicit invocation; never runs while tests or preflight run.
    internal static bool CreateIfAbsent(string path)
    {
        if (File.Exists(path)) return ReadAndValidate(path) is not null;
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(dir)) return false;
        Directory.CreateDirectory(dir);
        var token = SandboxWebhookPolicy.GenerateToken();
        try
        {
            using (var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using (var writer = new StreamWriter(stream,new UTF8Encoding(false)))
                writer.Write(token);
            // Lock down ACL on Windows; errors fail closed and remove the new file.
            if (OperatingSystem.IsWindows())
            {
                var owner = WindowsIdentity.GetCurrent().User
                    ?? throw new InvalidOperationException("Usuario Windows nao encontrado.");
                var acl = new FileSecurity();
                acl.SetOwner(owner);
                acl.SetAccessRuleProtection(true,false);
                acl.AddAccessRule(new FileSystemAccessRule(owner,FileSystemRights.FullControl,
                    AccessControlType.Allow));
                new FileInfo(path).SetAccessControl(acl);
            }
            return true;
        }
        catch
        {
            try { File.Delete(path); } catch { }
            return false;
        }
    }
}
