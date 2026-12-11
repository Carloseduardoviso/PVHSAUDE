using System.Net;
using System.Text;

internal static class AsaasProductionReadClientTests
{
    private sealed class FakeHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Calls++;
            if (req.Method != HttpMethod.Get ||
                req.RequestUri?.AbsoluteUri != "https://api.asaas.com/v3/myAccount/status/" ||
                !req.Headers.TryGetValues("access_token", out var keys) ||
                keys.Single() != "$aact_prod_fake" || req.Content is not null)
                throw new InvalidOperationException("Unexpected HTTP request");
            return Task.FromResult(new HttpResponseMessage(status) {
                Content = new StringContent(body,Encoding.UTF8,"application/json") });
        }
    }
    internal static async Task<bool> RunAsync()
    {
        var values = new Dictionary<string,string> {
            ["Asaas__Environment"]="Production", ["Asaas__Enabled"]="false",
            ["Asaas__Production__ApiKey"]="$aact_prod_fake",
            ["Asaas__Production__RemoteAccountId"]="account_test",
            ["Asaas__DatabaseIdentity"]=Guid.NewGuid().ToString(),
            ["Asaas__Production__AccountIdentity"]=Guid.NewGuid().ToString()
        };
        foreach(var f in AsaasProductionDiagnostics.Flags) values["Asaas__"+f]="false";
        const string okBody = """{"id":"account_test","commercialInfo":"APPROVED","bankAccountInfo":"PENDING","documentation":"PENDING","general":"PENDING"}""";
        bool all=true;
        async Task Check(string label, HttpStatusCode status, string body, bool expected, int calls)
        {
            using var handler=new FakeHandler(status,body);
            using var http = new HttpClient(handler);
            using var clientResult = await new AsaasProductionReadClient(http, k => values.GetValueOrDefault(k))
                .ReadAccountStatusAsync(CancellationToken.None);
            var pass = (clientResult is not null)==expected && handler.Calls==calls;
            Console.WriteLine((pass?"PASS: ":"FAIL: ")+label);
            all &=pass;
        }
        await Check("read only pending identity",HttpStatusCode.OK,okBody,true,1);
        await Check("wrong identity",HttpStatusCode.OK,okBody.Replace("account_test","another"),false,1);
        await Check("missing fields",HttpStatusCode.OK,"""{"id":"account_test"}""",false,1);
        await Check("no redirects",HttpStatusCode.Redirect,okBody,false,1);
        await Check("no unauthorized",HttpStatusCode.Unauthorized,okBody,false,1);
        values["Asaas__Enabled"]="true";
        await Check("production enabled blocked",HttpStatusCode.OK,okBody,false,0);
        values["Asaas__Enabled"]="false";
        values["Asaas__Production__ApiKey"]="$aact_hmlg_wrong";
        await Check("sandbox key blocked",HttpStatusCode.OK,okBody,false,0);
        values["Asaas__Production__ApiKey"]="$aact_prod_fake";
        foreach(var f in AsaasProductionDiagnostics.Flags)
        {
            values["Asaas__"+f]="true";
            await Check("blocked "+f,HttpStatusCode.OK,okBody,false,0);
            values["Asaas__"+f]="false";
        }
        values["Asaas__Production__RemoteAccountId"]="another";
        await Check("identity mismatch",HttpStatusCode.OK,okBody,false,1);
        return all;
    }
}
