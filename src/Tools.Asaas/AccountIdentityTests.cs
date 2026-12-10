using System.Text.Json;

internal static class AccountIdentityTests
{
    internal static bool Run()
    {
        const string id = "acc_sandbox_teste_123";
        using var valid = JsonDocument.Parse("""{"id":"acc_sandbox_teste_123"}""");
        using var missing = JsonDocument.Parse("""{"general":"APPROVED"}""");
        using var empty = JsonDocument.Parse("""{"id":""}""");
        using var number = JsonDocument.Parse("""{"id":123}""");
        var tests = new (string Name, JsonElement Value, string? Expected, bool Result)[]
        {
            ("Identidade coincidente",valid.RootElement,id,true),
            ("Identidade divergente",valid.RootElement,"acc_outra_conta",false),
            ("Identidade ausente",valid.RootElement,"",false),
            ("Resposta sem id",missing.RootElement,id,false),
            ("Resposta nula",default,id,false),
            ("ID remoto vazio",empty.RootElement,id,false),
            ("ID nao textual",number.RootElement,"123",false),
            ("ID contendo URL",valid.RootElement,id+"?next=evil",false),
            ("Comparacao sensivel a maiusculas",valid.RootElement,id.ToUpperInvariant(),false),
        };
        foreach (var test in tests)
        {
            if (AccountIdentityValidator.Matches(test.Value,test.Expected) != test.Result)
            {
                Console.Error.WriteLine("FAIL: "+test.Name);
                return false;
            }
            Console.WriteLine("PASS: "+test.Name);
        }
        Console.WriteLine("PASS: 9 casos C# sem rede, SQL ou segredos.");
        return true;
    }
}
