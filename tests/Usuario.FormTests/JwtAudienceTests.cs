using Microsoft.Extensions.Options;
using PVHSAUDE.Application.AppService;
using PVHSAUDE.Application.ViewModels;
using PVHSAUDE.Domain.Enuns;
using PVHSAUDE.Infra.Helper.Settings;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Text;
public static class JwtAudienceTests {
 public static void Run(){
 var settings=new JwtSetting{Issuer="teste-emissor",Audience="teste-api",SecretKey=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N")};
 var svc=new AppJwtService(Options.Create(settings));
 var handler=new JwtSecurityTokenHandler();
 foreach(var role in Enum.GetValues<Role>()){
 var user=new UsuarioVm{Email="teste@example.invalid",NomeCompleto="Teste",Role=role};
 var token=svc.GenereteToken(user);
 if(!handler.ReadJwtToken(token).Audiences.Contains(settings.Audience))throw new Exception("Audience ausente");
 var parameters=new TokenValidationParameters{ValidateIssuer=true,ValidIssuer=settings.Issuer,ValidateAudience=true,ValidAudience=settings.Audience,ValidateLifetime=true,ValidateIssuerSigningKey=true,IssuerSigningKey=new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SecretKey))};
 handler.ValidateToken(token,parameters,out _);
 parameters.ValidAudience="outra-api";
 try{handler.ValidateToken(token,parameters,out _);throw new Exception("Audience incorreto aceito");}catch(SecurityTokenInvalidAudienceException){}
 var semAudience=handler.CreateEncodedJwt(new SecurityTokenDescriptor{Issuer=settings.Issuer,Expires=DateTime.UtcNow.AddMinutes(5),SigningCredentials=new SigningCredentials(parameters.IssuerSigningKey,SecurityAlgorithms.HmacSha256)});
 parameters.ValidAudience=settings.Audience;
 try{handler.ValidateToken(semAudience,parameters,out _);throw new Exception("Audience ausente aceito");}catch(SecurityTokenInvalidAudienceException){}
 if(!svc.ValidateTokenForgotPassword(svc.GenereteTokenForgotPassword(user)))throw new Exception("Recuperacao invalida");
 Console.WriteLine("PASS JWT Audience: "+role);
 }
 }
}
