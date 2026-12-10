using Microsoft.AspNetCore.Identity;

namespace CapitalTec.Api.Seguridad;

/// <summary>Mensajes de validación de usuarios y contraseñas en español.</summary>
public class MensajesIdentidad : IdentityErrorDescriber
{
    private static IdentityError E(string codigo, string texto) => new() { Code = codigo, Description = texto };

    public override IdentityError PasswordTooShort(int length) => E(nameof(PasswordTooShort), $"La contraseña debe tener al menos {length} caracteres.");
    public override IdentityError PasswordRequiresDigit() => E(nameof(PasswordRequiresDigit), "La contraseña debe tener al menos un número.");
    public override IdentityError PasswordRequiresUpper() => E(nameof(PasswordRequiresUpper), "La contraseña debe tener al menos una mayúscula.");
    public override IdentityError PasswordRequiresLower() => E(nameof(PasswordRequiresLower), "La contraseña debe tener al menos una minúscula.");
    public override IdentityError PasswordRequiresNonAlphanumeric() => E(nameof(PasswordRequiresNonAlphanumeric), "La contraseña debe tener al menos un símbolo (por ejemplo # ! @).");
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) => E(nameof(PasswordRequiresUniqueChars), $"La contraseña debe tener al menos {uniqueChars} caracteres distintos.");
    public override IdentityError PasswordMismatch() => E(nameof(PasswordMismatch), "La contraseña actual no es correcta.");
    public override IdentityError DuplicateUserName(string userName) => E(nameof(DuplicateUserName), $"El usuario {userName} ya existe.");
    public override IdentityError InvalidUserName(string? userName) => E(nameof(InvalidUserName), $"El usuario \"{userName}\" solo puede tener letras, números y . _ - @");
    public override IdentityError DuplicateEmail(string email) => E(nameof(DuplicateEmail), $"El correo {email} ya está registrado.");
    public override IdentityError InvalidEmail(string? email) => E(nameof(InvalidEmail), $"El correo \"{email}\" no es válido.");
    public override IdentityError UserAlreadyInRole(string role) => E(nameof(UserAlreadyInRole), $"El usuario ya tiene el rol {role}.");
    public override IdentityError UserNotInRole(string role) => E(nameof(UserNotInRole), $"El usuario no tiene el rol {role}.");
    public override IdentityError ConcurrencyFailure() => E(nameof(ConcurrencyFailure), "Otro usuario modificó este registro. Vuelva a cargarlo.");
    public override IdentityError DefaultError() => E(nameof(DefaultError), "No se pudo completar la operación.");
}
