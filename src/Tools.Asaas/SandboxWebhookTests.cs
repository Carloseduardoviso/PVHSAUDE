internal static class SandboxWebhookTests
{
    internal static bool Run()
    {
        var key = "$aact_hmlg_MOCK_SEM_ACESSO";
        var token = SandboxWebhookPolicy.GenerateToken();
        var cases = new (string Name,string? Url,string? Email,string? Token,string? Key,bool Receiver,bool Complete,int Count,bool Expected)[]
        {
            ("Preflight aprovado","https://homologacao.trycloudflare.com","teste@example.invalid",token,key,true,true,0,true),
            ("URL HTTP bloqueada","http://homologacao.trycloudflare.com","teste@example.invalid",token,key,true,true,0,false),
            ("Host indevido bloqueado","https://example.com","teste@example.invalid",token,key,true,true,0,false),
            ("URL com caminho bloqueada","https://homologacao.trycloudflare.com/evil","teste@example.invalid",token,key,true,true,0,false),
            ("Email invalido","https://homologacao.trycloudflare.com","invalido",token,key,true,true,0,false),
            ("Token ausente","https://homologacao.trycloudflare.com","teste@example.invalid","",key,true,true,0,false),
            ("Token curto","https://homologacao.trycloudflare.com","teste@example.invalid","abc",key,true,true,0,false),
            ("Token reutiliza API Key","https://homologacao.trycloudflare.com","teste@example.invalid",key,key,true,true,0,false),
            ("API Key Production","https://homologacao.trycloudflare.com","teste@example.invalid",token,"$aact_prod_MOCK",true,true,0,false),
            ("Receptor nao confirmado","https://homologacao.trycloudflare.com","teste@example.invalid",token,key,false,true,0,false),
            ("Listagem paginada incompleta","https://homologacao.trycloudflare.com","teste@example.invalid",token,key,true,false,0,false),
            ("Webhook preexistente","https://homologacao.trycloudflare.com","teste@example.invalid",token,key,true,true,1,false)
        };
        int passed=0;
        foreach(var x in cases)
        {
            bool actual=SandboxWebhookPolicy.CanPrepareRegistration(x.Url,x.Email,x.Token,x.Key,x.Receiver,x.Complete,x.Count);
            if(actual != x.Expected){ Console.WriteLine("FAIL: "+x.Name); return false; }
            passed++;
            Console.WriteLine("PASS: "+x.Name);
        }
        if(token.Length != 64 || token.Contains('=') || !SandboxWebhookPolicy.ValidToken(token))
            return false;
        Console.WriteLine("PASS: token aleatorio 48 bytes base64url valido"); passed++;
        if(SandboxWebhookPolicy.AllowedEvents.Length != 4 ||
            SandboxWebhookPolicy.AllowedEvents.Distinct(StringComparer.Ordinal).Count() != 4)
            return false;
        Console.WriteLine("PASS: quatro eventos autorizados"); passed++;
        var temp=Path.Combine(Path.GetTempPath(),"PVH-Asaas-Webhook-"+Guid.NewGuid().ToString("N"));
        try
        {
            if(SandboxWebhookTokenStore.ReadAndValidate(temp) is not null) return false;
            Console.WriteLine("PASS: token inexistente nao e criado pelo preflight"); passed++;
            if(!SandboxWebhookTokenStore.CreateIfAbsent(temp)) return false;
            var first=SandboxWebhookTokenStore.ReadAndValidate(temp);
            if(!SandboxWebhookPolicy.ValidToken(first) || !SandboxWebhookTokenStore.CreateIfAbsent(temp) ||
                !string.Equals(first,SandboxWebhookTokenStore.ReadAndValidate(temp),StringComparison.Ordinal))
                return false;
            Console.WriteLine("PASS: token criado explicitamente com reuso idempotente"); passed++;
        }
        finally { try{ File.Delete(temp); }catch{ } }
        Console.WriteLine($"PASS: {passed}/16 testes webhook C# offline; nenhum cadastro remoto.");
        return passed == 16;
    }
}
