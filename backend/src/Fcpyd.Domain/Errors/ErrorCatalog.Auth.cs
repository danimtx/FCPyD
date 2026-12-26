namespace Fcpyd.Domain.Errors;

public static partial class ErrorCatalog
{
    /// <summary>
    /// Errores del Módulo 0: autenticación, sesiones JWT/Refresh Token, primer ingreso y OTP.
    /// </summary>
    public static class Auth
    {
        /// <summary>El C.I., complemento o contraseña ingresados en el login no son correctos.</summary>
        public static readonly ErrorDefinition InvalidCredentials =
            new(401, "CREDENCIALES_INVALIDAS", "El C.I. o la contraseña son incorrectos.");

        /// <summary>La cuenta está inactiva o bloqueada por retiro definitivo del fondo.</summary>
        public static readonly ErrorDefinition AccountInactive =
            new(403, "CUENTA_INACTIVA", "Tu cuenta se encuentra inactiva. Comunícate con la administración del FCPyD.");

        /// <summary>La cuenta fue bloqueada temporalmente por exceder 5 intentos fallidos de login.</summary>
        public static readonly ErrorDefinition AccountLocked =
            new(423, "CUENTA_BLOQUEADA_TEMPORALMENTE", "Cuenta bloqueada temporalmente por múltiples intentos fallidos. Intenta nuevamente en 15 minutos.");

        /// <summary>El refresh token enviado no existe, fue revocado o ya expiró.</summary>
        public static readonly ErrorDefinition InvalidRefreshToken =
            new(401, "REFRESH_TOKEN_INVALIDO", "La sesión expiró o no es válida. Inicia sesión nuevamente.");

        /// <summary>El usuario ya cuenta con un correo verificado y no requiere solicitar OTP de primer ingreso.</summary>
        public static readonly ErrorDefinition EmailAlreadyVerified =
            new(409, "EMAIL_YA_VERIFICADO", "Tu correo electrónico ya se encuentra verificado.");

        /// <summary>El correo electrónico ingresado ya está asociado a otra cuenta registrada.</summary>
        public static readonly ErrorDefinition EmailInUse =
            new(409, "EMAIL_EN_USO", "El correo electrónico ya está registrado por otro usuario.");

        /// <summary>El usuario solicitó un nuevo código OTP antes de cumplir el cooldown de 2 minutos.</summary>
        public static readonly ErrorDefinition OtpCooldownActive =
            new(429, "OTP_COOLDOWN_ACTIVO", "Debes esperar 2 minutos antes de solicitar un nuevo código de verificación.");

        /// <summary>El usuario superó el tope máximo de 3 códigos OTP enviados en la última hora.</summary>
        public static readonly ErrorDefinition OtpHourlyLimitExceeded =
            new(429, "OTP_LIMITE_HORA_EXCEDIDO", "Alcanzaste el límite de solicitudes de código por hora. Intenta más tarde.");

        /// <summary>El código OTP ingresado superó su tiempo de validez de 2 minutos.</summary>
        public static readonly ErrorDefinition OtpExpired =
            new(400, "OTP_EXPIRADO", "El código de verificación ha expirado. Solicita uno nuevo.");

        /// <summary>El código OTP ingresado no coincide o ya fue utilizado anteriormente.</summary>
        public static readonly ErrorDefinition OtpInvalid =
            new(400, "OTP_INVALIDO", "El código de verificación es incorrecto o ya fue utilizado.");

        /// <summary>Se superó el máximo de 5 intentos fallidos al validar el código OTP actual.</summary>
        public static readonly ErrorDefinition OtpMaxAttempts =
            new(429, "OTP_MAX_INTENTOS", "Superaste el número máximo de intentos. Solicita un nuevo código de verificación.");
    }
}
