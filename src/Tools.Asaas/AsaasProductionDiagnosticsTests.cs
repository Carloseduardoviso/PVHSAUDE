using System.Net;
using System.Text;
internal static class AsaasProductionDiagnosticsTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Calls++;
            if (r.Method != HttpMethod.Get || r.RequestUri != AsaasProductionDiagnostics.Endpoint ||
                r.Headers.GetValues("access_token").Single() != "$aact_prod_fake")
                throw new InvalidOperationException("Unexpected request");
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
    internal static async Task<bool> RunAsync()
    {
        var config = new Dictionary<string,string> {
            ["Asaas__Environment"]="Production", ["Asaas__Enabled"]="false",
            ["Asaas__Production__ApiKey"]="$aact_prod_fake",
            ["Asaas__Production__RemoteAccountId"]="account_test",
            ["Asaas__DatabaseIdentity"]=Guid.NewGuid().ToString(),
            ["Asaas__Production__AccountIdentity"]=Guid.NewGuid().ToString()
        };
        foreach(var f in AsaasProductionDiagnostics.Flags) config["Asaas__"+f]="false";
        const string valid = """{"id":"account_test","commercialInfo":"APPROVED","bankAccountInfo":"PENDING","documentation":"PENDING","general":"PENDING"}""";
        async Task<bool> Check(string label, string body, HttpStatusCode status, bool expected, int calls)
        {
            using var h = new Handler(status, body);
            using var http = new HttpClient(h);
            var result = await AsaasProductionDiagnostics.RunAsync(k => config.GetValueOrDefault(k), http, CancellationToken.None);
            bool ok = result == expected && h.Calls == calls;
            Console.WriteLine((ok ? "PASS: " : "FAIL: ") + label);
            return ok;
        }
        bool all = await Check("pending account read only",valid,HttpStatusCode.OK,true,1);
        all &= await Check("wrong account",valid.Replace("account_test","other"),HttpStatusCode.OK,false,1);
        all &= await Check("missing status","{\"id\":\"account_test\"}",HttpStatusCode.OK,false,1);
        all &= await Check("redirect",valid,HttpStatusCode.Redirect,false,1);
        all &= await Check("unauthorized",valid,HttpStatusCode.Unauthorized,false,1);
        foreach(var f in AsaasProductionDiagnostics.Flags.Append("Enabled"))
        {
            config["Asaas__"+f]="true";
            all &= await Check("blocked "+f,valid,HttpStatusCode.OK,false,0);
            config["Asaas__"+f]="false";
        }
        config["Asaas__Production__ApiKey"]="$aact_hmlg_fake";
        all &= await Check("sandbox key blocked",valid,HttpStatusCode.OK,false,0);
        return all;
    }
}
