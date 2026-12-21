using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace VelsatBackendAPI.Controllers
{
    // Exige un token válido cuya cuenta sea la del parámetro codusuario, y responde con { "mensaje" }.
    // Se ejecuta antes que la validación automática del cuerpo para que esta también use "mensaje".
    public class TokenCuentaAttribute : ActionFilterAttribute
    {
        public TokenCuentaAttribute()
        {
            Order = -3000;
        }

        public override void OnActionExecuting(ActionExecutingContext context)
        {
            var usuario = context.HttpContext.User;
            string? cuenta = usuario.Identity?.IsAuthenticated == true
                ? usuario.FindFirstValue(ClaimTypes.NameIdentifier)
                : null;

            if (cuenta == null)
            {
                context.Result = Error(401, "Sin token o token vencido. Vuelve a iniciar sesión.");
                return;
            }

            string codusuario = context.HttpContext.Request.Query["codusuario"].ToString().Trim();

            if (codusuario.Length == 0)
            {
                context.Result = Error(400, "El parámetro codusuario es requerido.");
            }
            else if (!codusuario.Equals(cuenta, StringComparison.OrdinalIgnoreCase))
            {
                context.Result = Error(401, "El codusuario no corresponde al usuario del token.");
            }
            else if (!context.ModelState.IsValid)
            {
                context.Result = Error(400, "Hay datos con un formato no válido.");
            }
        }

        private static ObjectResult Error(int codigo, string mensaje) =>
            new(new { mensaje }) { StatusCode = codigo };
    }
}
