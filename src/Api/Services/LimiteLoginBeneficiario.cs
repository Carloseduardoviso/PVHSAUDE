using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;

namespace PVHSAUDE.Api.Services;

public sealed class LimiteLoginBeneficiario : IDisposable
{
    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(cpf =>
        RateLimitPartition.GetSlidingWindowLimiter(cpf, _ => new SlidingWindowRateLimiterOptions
        {
            PermitLimit = 5, Window = TimeSpan.FromMinutes(5), SegmentsPerWindow = 5,
            QueueLimit = 0, AutoReplenishment = true
        }));

    public bool Permitir(string cpf)
    {
        var normalizado = new string(cpf.Where(char.IsDigit).ToArray());
        if (normalizado.Length != 11) return false;
        var chave = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado)));
        using var lease = limiter.AttemptAcquire(chave);
        return lease.IsAcquired;
    }

    public void Dispose() => limiter.Dispose();
}
