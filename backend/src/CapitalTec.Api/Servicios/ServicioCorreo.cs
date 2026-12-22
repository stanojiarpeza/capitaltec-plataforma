using System.Net;
using System.Net.Mail;
using System.Text;

namespace CapitalTec.Api.Servicios;

/// <summary>
/// Envío de correo por SMTP (puerto 587 con STARTTLS). Se activa solo si la configuración tiene Correo:Servidor.
/// Configuración (en el servidor, variables Correo__X del .env; en la laptop, user-secrets):
///   Correo:Servidor, Correo:Puerto (587), Correo:Usuario, Correo:Clave, Correo:Remitente, Correo:NombreRemitente,
///   Correo:Ssl (true), Correo:SoloA (modo prueba: todo va solo a esa dirección, sin copias).
/// La clave nunca se registra en los logs.
/// </summary>
public class ServicioCorreo
{
    private readonly IConfiguration _cfg;

    public ServicioCorreo(IConfiguration cfg) => _cfg = cfg;

    public bool Activo => !string.IsNullOrWhiteSpace(_cfg["Correo:Servidor"]) && !string.IsNullOrWhiteSpace(Remitente);
    public string? SoloA => Limpio(_cfg["Correo:SoloA"]);
    private string? Remitente => Limpio(_cfg["Correo:Remitente"]) ?? Limpio(_cfg["Correo:Usuario"]);

    public async Task EnviarAsync(string para, IEnumerable<string> copia, string asunto, string html, CancellationToken ct)
    {
        if (!Activo) throw new InvalidOperationException("El correo no está configurado (falta Correo:Servidor o Correo:Remitente).");

        var copias = copia.Where(c => !string.IsNullOrWhiteSpace(c)).ToList();
        using var msg = new MailMessage
        {
            From = new MailAddress(Remitente!, _cfg["Correo:NombreRemitente"] ?? "CapitalTec · Plataforma", Encoding.UTF8),
            Subject = asunto,
            SubjectEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            BodyEncoding = Encoding.UTF8,
        };

        if (SoloA is { } prueba)
        {
            // Modo prueba: no llega a nadie más; el cuerpo indica a quién habría ido
            msg.To.Add(prueba);
            msg.Subject = "[PRUEBA] " + asunto;
            msg.Body = $"<p style=\"background:#fff3cd;padding:8px\"><b>Modo prueba.</b> Para: {WebUtility.HtmlEncode(para)}" +
                       (copias.Count > 0 ? $" · Copia: {WebUtility.HtmlEncode(string.Join(", ", copias))}" : "") + "</p>" + html;
        }
        else
        {
            msg.To.Add(para);
            foreach (var c in copias) msg.CC.Add(c);
            msg.Body = html;
        }

        using var smtp = new SmtpClient(_cfg["Correo:Servidor"], int.TryParse(_cfg["Correo:Puerto"], out var p) ? p : 587)
        {
            EnableSsl = !bool.TryParse(_cfg["Correo:Ssl"], out var ssl) || ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network,
            Timeout = 30000,
        };
        if (!string.IsNullOrWhiteSpace(_cfg["Correo:Usuario"]))
            smtp.Credentials = new NetworkCredential(_cfg["Correo:Usuario"], _cfg["Correo:Clave"]);

        await smtp.SendMailAsync(msg, ct);
    }

    private static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
