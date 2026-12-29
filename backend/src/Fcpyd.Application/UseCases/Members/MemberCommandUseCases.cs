using Fcpyd.Application.DTOs.Members;
using Fcpyd.Application.Ports.Persistence;
using Fcpyd.Application.Ports.Services;
using Fcpyd.Application.Validators;
using Fcpyd.Domain.Entities;
using Fcpyd.Domain.Enums;
using Fcpyd.Domain.Errors;
using Fcpyd.Domain.Exceptions;
using Fcpyd.Domain.Services;
using Fcpyd.Domain.ValueObjects;

namespace Fcpyd.Application.UseCases.Members;

/// <summary>
/// Alta atómica de socio nuevo: crea Usuario (clave inicial = dígitos C.I., email verificado),
/// Socio cifrado (con phone opcional), Afiliación #1 y asiento APORTE_INICIAL en Kardex.
/// </summary>
public sealed class CreateMemberUseCase
{
    private readonly IUserRepository _userRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPasswordHasher _passwordHasher;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly IBlindIndexService _blindIndex;
    private readonly IMemberSearchCacheService _searchCache;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public CreateMemberUseCase(
        IUserRepository userRepository,
        IMemberRepository memberRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IUnitOfWork unitOfWork,
        IPasswordHasher passwordHasher,
        IPiiEncryptionService piiEncryption,
        IBlindIndexService blindIndex,
        IMemberSearchCacheService searchCache,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _userRepository = userRepository;
        _memberRepository = memberRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _unitOfWork = unitOfWork;
        _passwordHasher = passwordHasher;
        _piiEncryption = piiEncryption;
        _blindIndex = blindIndex;
        _searchCache = searchCache;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<CreateMemberResponse> ExecuteAsync(CreateMemberRequest request, CancellationToken cancellationToken = default)
    {
        var identity = CarnetIdentidad.Create(request.Ci, request.Complement);
        var normalizedEmail = InputValidators.ValidateEmail(request.Email);
        var normalizedPhone = InputValidators.ValidateOptionalPhone(request.Phone);

        var errors = new Dictionary<string, string[]>();
        var firstName = request.FirstName?.Trim() ?? string.Empty;
        var lastName = request.LastName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(firstName) || firstName.Length > 120)
            errors["firstName"] = ["El nombre es obligatorio y no puede superar 120 caracteres."];
        if (string.IsNullOrWhiteSpace(lastName) || lastName.Length > 120)
            errors["lastName"] = ["El apellido es obligatorio y no puede superar 120 caracteres."];
        if (request.JoinMonth < 1 || request.JoinMonth > 12 || request.JoinYear < 2000 || request.JoinYear > 2100)
            errors["joinMonth"] = ["El mes de ingreso debe estar entre 1 y 12 y el año debe ser válido."];

        var initialDeposit = Money.Round(request.InitialDepositAmount ?? Member.DefaultInitialDeposit);
        if (initialDeposit <= 0.00m)
            errors["initialDepositAmount"] = ["El aporte inicial debe ser mayor a Bs. 0.00."];

        var monthlyFee = Money.Round(request.MonthlyFee);
        if (monthlyFee < Member.MinimumMonthlyFee)
            errors["monthlyFee"] = [$"La cuota mensual mínima permitida es Bs. {Member.MinimumMonthlyFee:F2}."];

        if (errors.Count > 0)
            throw new DomainException(ErrorCatalog.Common.ValidationFailed, validationErrors: errors);

        var ciHash = _blindIndex.ComputeHash(identity.ToBlindIndexInput());
        var emailHash = _blindIndex.ComputeHash(normalizedEmail);

        if (await _userRepository.ExistsByCiHashAsync(ciHash, excludeUserId: null, cancellationToken))
            throw new DomainException(ErrorCatalog.Members.DuplicateCi);

        if (await _userRepository.ExistsByEmailHashAsync(emailHash, excludeUserId: null, cancellationToken))
            throw new DomainException(ErrorCatalog.Auth.EmailInUse);

        var activeFiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);

        var nowUtc = _clock.UtcNow;
        var movementDate = _clock.LaPazToday;
        var actorId = _currentUser.UserId;

        var ciEncrypted = _piiEncryption.Encrypt(identity.Ci);
        var complementEncrypted = _piiEncryption.EncryptNullable(identity.Complement);
        var emailEncrypted = _piiEncryption.Encrypt(normalizedEmail);
        var firstNameEncrypted = _piiEncryption.Encrypt(firstName);
        var lastNameEncrypted = _piiEncryption.Encrypt(lastName);
        var phoneEncrypted = _piiEncryption.EncryptNullable(normalizedPhone);

        // Contraseña inicial por defecto = únicamente los dígitos base del C.I. (sin complemento)
        var initialPasswordHash = _passwordHasher.Hash(identity.Ci);

        var response = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var user = User.Create(
                ciEncrypted,
                complementEncrypted,
                ciHash,
                emailEncrypted,
                emailHash,
                emailVerified: true,
                passwordHash: initialPasswordHash,
                mustChangePassword: true,
                role: UserRole.SOCIO,
                nowUtc: nowUtc);

            var member = Member.Create(
                user.Id,
                ciEncrypted,
                complementEncrypted,
                ciHash,
                firstNameEncrypted,
                lastNameEncrypted,
                phoneEncrypted,
                monthlyFee,
                actorId,
                nowUtc);

            var affiliation = Affiliation.CreateNew(
                member.Id,
                affiliationNumber: 1,
                request.JoinYear,
                request.JoinMonth,
                initialDeposit,
                actorId,
                nowUtc);

            var initialMovement = KardexMovement.Create(
                affiliationId: affiliation.Id,
                fiscalYearId: activeFiscalYear.Id,
                movementDate: movementDate,
                periodYear: request.JoinYear,
                periodMonth: request.JoinMonth,
                movementType: KardexMovementType.APORTE_INICIAL,
                amount: initialDeposit,
                previousBalance: 0.00m,
                resultingBalance: initialDeposit,
                appliedRate: null,
                originMovementId: null,
                observation: "Aporte inicial de afiliación",
                createdBy: actorId,
                nowUtc: nowUtc);

            await _userRepository.AddAsync(user, ct);
            await _memberRepository.AddAsync(member, ct);
            await _affiliationRepository.AddAsync(affiliation, ct);
            await _kardexRepository.AddAsync(initialMovement, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new CreateMemberResponse(
                Id: member.Id,
                UserId: user.Id,
                AffiliationId: affiliation.Id,
                Ci: identity.Ci,
                Complement: identity.Complement,
                FullName: $"{firstName} {lastName}",
                Email: normalizedEmail,
                Phone: normalizedPhone,
                MonthlyFee: member.MonthlyFee,
                CurrentBalance: affiliation.CurrentBalance);
        }, cancellationToken);

        _searchCache.Invalidate();
        return response;
    }
}

/// <summary>
/// Edita datos personales de un socio. Solo ADMINISTRADOR puede cambiar ci, complement o email.
/// Nunca modifica monthlyFee ni saldos.
/// </summary>
public sealed class UpdateMemberUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IUserRepository _userRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IPiiEncryptionService _piiEncryption;
    private readonly IBlindIndexService _blindIndex;
    private readonly IMemberSearchCacheService _searchCache;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public UpdateMemberUseCase(
        IMemberRepository memberRepository,
        IUserRepository userRepository,
        IUnitOfWork unitOfWork,
        IPiiEncryptionService piiEncryption,
        IBlindIndexService blindIndex,
        IMemberSearchCacheService searchCache,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _userRepository = userRepository;
        _unitOfWork = unitOfWork;
        _piiEncryption = piiEncryption;
        _blindIndex = blindIndex;
        _searchCache = searchCache;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<UpdateMemberResponse> ExecuteAsync(
        Guid memberId,
        UpdateMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        var identity = CarnetIdentidad.Create(request.Ci, request.Complement);
        var normalizedPhone = InputValidators.ValidateOptionalPhone(request.Phone);

        var errors = new Dictionary<string, string[]>();
        var firstName = request.FirstName?.Trim() ?? string.Empty;
        var lastName = request.LastName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(firstName) || firstName.Length > 120)
            errors["firstName"] = ["El nombre es obligatorio y no puede superar 120 caracteres."];
        if (string.IsNullOrWhiteSpace(lastName) || lastName.Length > 120)
            errors["lastName"] = ["El apellido es obligatorio y no puede superar 120 caracteres."];
        if (errors.Count > 0)
            throw new DomainException(ErrorCatalog.Common.ValidationFailed, validationErrors: errors);

        string? normalizedEmail = null;
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            normalizedEmail = InputValidators.ValidateEmail(request.Email);
        }

        var member = await _memberRepository.GetByIdAsync(memberId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var user = await _userRepository.GetByIdAsync(member.UserId, cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Members.NotFound);

        var newCiHash = _blindIndex.ComputeHash(identity.ToBlindIndexInput());
        var ciChanged = !string.Equals(newCiHash, member.CiHash, StringComparison.Ordinal);

        var newEmailHash = normalizedEmail is null ? null : _blindIndex.ComputeHash(normalizedEmail);
        var emailChanged = !string.Equals(newEmailHash, user.EmailHash, StringComparison.Ordinal);

        if ((ciChanged || emailChanged) && _currentUser.Role != UserRole.ADMINISTRADOR)
        {
            throw new DomainException(
                ErrorCatalog.Common.Forbidden,
                "Solo un Administrador puede modificar el C.I., complemento o correo electrónico del socio.");
        }

        if (ciChanged && await _userRepository.ExistsByCiHashAsync(newCiHash, excludeUserId: user.Id, cancellationToken))
            throw new DomainException(ErrorCatalog.Members.DuplicateCi);

        if (emailChanged && newEmailHash is not null &&
            await _userRepository.ExistsByEmailHashAsync(newEmailHash, excludeUserId: user.Id, cancellationToken))
            throw new DomainException(ErrorCatalog.Auth.EmailInUse);

        var nowUtc = _clock.UtcNow;

        await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            member.UpdatePersonalData(
                _piiEncryption.Encrypt(firstName),
                _piiEncryption.Encrypt(lastName),
                _piiEncryption.EncryptNullable(normalizedPhone),
                nowUtc);

            if (ciChanged)
            {
                var ciEnc = _piiEncryption.Encrypt(identity.Ci);
                var compEnc = _piiEncryption.EncryptNullable(identity.Complement);
                member.UpdateIdentity(ciEnc, compEnc, newCiHash, nowUtc);
                user.UpdateIdentity(ciEnc, compEnc, newCiHash, nowUtc);
            }

            if (emailChanged && normalizedEmail is not null && newEmailHash is not null)
            {
                var emailEnc = _piiEncryption.Encrypt(normalizedEmail);
                user.UpdateEmail(emailEnc, newEmailHash, emailVerified: true, nowUtc);
            }

            await _unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        _searchCache.Invalidate();

        return new UpdateMemberResponse(
            Id: member.Id,
            Ci: identity.Ci,
            Complement: identity.Complement,
            FirstName: firstName,
            LastName: lastName,
            Email: normalizedEmail ?? _piiEncryption.DecryptNullable(user.EmailEncrypted),
            Phone: normalizedPhone,
            EmailVerified: user.EmailVerified);
    }
}

/// <summary>
/// Procesa el reingreso de un socio retirado en modo RECOVERY (>= 50% retiro definitivo)
/// o NEW_AFFILIATION (cierra la anterior definitivamente y abre nueva afiliación con carencia 1/3).
/// </summary>
public sealed class RejoinMemberUseCase
{
    private readonly IMemberRepository _memberRepository;
    private readonly IUserRepository _userRepository;
    private readonly IAffiliationRepository _affiliationRepository;
    private readonly IFiscalYearRepository _fiscalYearRepository;
    private readonly IKardexRepository _kardexRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IMemberSearchCacheService _searchCache;
    private readonly ICurrentUserService _currentUser;
    private readonly IDateTimeProvider _clock;

    public RejoinMemberUseCase(
        IMemberRepository memberRepository,
        IUserRepository userRepository,
        IAffiliationRepository affiliationRepository,
        IFiscalYearRepository fiscalYearRepository,
        IKardexRepository kardexRepository,
        IUnitOfWork unitOfWork,
        IMemberSearchCacheService searchCache,
        ICurrentUserService currentUser,
        IDateTimeProvider clock)
    {
        _memberRepository = memberRepository;
        _userRepository = userRepository;
        _affiliationRepository = affiliationRepository;
        _fiscalYearRepository = fiscalYearRepository;
        _kardexRepository = kardexRepository;
        _unitOfWork = unitOfWork;
        _searchCache = searchCache;
        _currentUser = currentUser;
        _clock = clock;
    }

    public async Task<RejoinMemberResponse> ExecuteAsync(
        Guid memberId,
        RejoinMemberRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<RejoinMode>(request.Mode?.Trim(), ignoreCase: true, out var mode))
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["mode"] = ["El modo de reingreso debe ser RECOVERY o NEW_AFFILIATION."]
                });
        }

        if (request.RejoinMonth < 1 || request.RejoinMonth > 12 || request.RejoinYear < 2000 || request.RejoinYear > 2100)
        {
            throw new DomainException(
                ErrorCatalog.Common.ValidationFailed,
                validationErrors: new Dictionary<string, string[]>
                {
                    ["rejoinMonth"] = ["El periodo de reingreso debe tener un año válido y un mes entre 1 y 12."]
                });
        }

        var depositAmount = Money.Round(
            request.InitialDepositAmount ?? (mode == RejoinMode.NEW_AFFILIATION ? Member.DefaultInitialDeposit : 0.00m));

        var activeFiscalYear = await _fiscalYearRepository.GetActiveAsync(cancellationToken)
            ?? throw new DomainException(ErrorCatalog.Kardex.ActiveFiscalYearNotFound);

        var nowUtc = _clock.UtcNow;
        var movementDate = _clock.LaPazToday;
        var actorId = _currentUser.UserId;

        var response = await _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var member = await _memberRepository.GetByIdAsync(memberId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var user = await _userRepository.GetByIdAsync(member.UserId, ct)
                ?? throw new DomainException(ErrorCatalog.Members.NotFound);

            var affiliations = await _affiliationRepository.GetByMemberIdForUpdateAsync(member.Id, ct);

            RejoinValidator.Validate(affiliations, mode, depositAmount, request.MonthlyFee);

            var latest = affiliations.OrderByDescending(a => a.AffiliationNumber).FirstOrDefault();
            Affiliation targetAffiliation;
            KardexMovementType movementType;

            if (mode == RejoinMode.RECOVERY)
            {
                targetAffiliation = latest!;
                targetAffiliation.Recover(depositAmount);
                movementType = KardexMovementType.APORTE_RECUPERACION;
            }
            else
            {
                if (latest is not null && latest.Status == AffiliationStatus.RETIRADA_RECUPERABLE)
                {
                    latest.ClosePermanently();
                }

                var nextNumber = (latest?.AffiliationNumber ?? 0) + 1;
                targetAffiliation = Affiliation.CreateNew(
                    member.Id,
                    nextNumber,
                    request.RejoinYear,
                    request.RejoinMonth,
                    depositAmount,
                    actorId,
                    nowUtc);

                await _affiliationRepository.AddAsync(targetAffiliation, ct);
                movementType = KardexMovementType.APORTE_INICIAL;
            }

            member.UpdateMonthlyFee(request.MonthlyFee, nowUtc);
            user.Activate(nowUtc);

            var movement = KardexMovement.Create(
                affiliationId: targetAffiliation.Id,
                fiscalYearId: activeFiscalYear.Id,
                movementDate: movementDate,
                periodYear: request.RejoinYear,
                periodMonth: request.RejoinMonth,
                movementType: movementType,
                amount: depositAmount,
                previousBalance: 0.00m,
                resultingBalance: depositAmount,
                appliedRate: null,
                originMovementId: null,
                observation: mode == RejoinMode.RECOVERY
                    ? "Reingreso por recuperación de cuenta"
                    : $"Reingreso como nueva afiliación #{targetAffiliation.AffiliationNumber}",
                createdBy: actorId,
                nowUtc: nowUtc);

            await _kardexRepository.AddAsync(movement, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return new RejoinMemberResponse(
                MemberId: member.Id,
                AffiliationId: targetAffiliation.Id,
                AffiliationNumber: targetAffiliation.AffiliationNumber,
                Mode: mode.ToString(),
                Status: targetAffiliation.Status.ToString(),
                CurrentBalance: Money.Round(targetAffiliation.CurrentBalance),
                GracePeriodCompleted: targetAffiliation.GracePeriodCompleted,
                Message: "Reingreso registrado correctamente.");
        }, cancellationToken);

        _searchCache.Invalidate();
        return response;
    }
}
