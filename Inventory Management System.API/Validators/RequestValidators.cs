using FluentValidation;
using Inventory_Management_System.API.Controllers;

namespace Inventory_Management_System.API.Validators;

public sealed class RegisterValidator : AbstractValidator<AuthController.RegisterRequest>
{
    public RegisterValidator()
    {
        RuleFor(request => request.Username).NotEmpty().MaximumLength(100);
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.Password).NotEmpty().MinimumLength(8)
            .Matches("[A-Z]").Matches("[a-z]").Matches("[0-9]").Matches("[^a-zA-Z0-9]");
    }

public sealed class VerifyResetOtpValidator : AbstractValidator<AuthController.VerifyResetOtpRequest>
{
    public VerifyResetOtpValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.Otp).NotEmpty().Matches("^\\d{6}$");
    }
}

public sealed class ResetPasswordValidator : AbstractValidator<AuthController.ResetPasswordRequest>
{
    public ResetPasswordValidator()
    {
        RuleFor(request => request.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(request => request.ResetToken).NotEmpty();
        RuleFor(request => request.NewPassword).NotEmpty().MinimumLength(8)
            .Matches("[A-Z]").Matches("[a-z]").Matches("[0-9]").Matches("[^a-zA-Z0-9]");
    }
}
}

public sealed class CategoryRequestValidator : AbstractValidator<CategoriesController.CategoryRequest>
{
    public CategoryRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(150);
        RuleFor(request => request.Description).MaximumLength(1000);
    }
}

public sealed class ProductRequestValidator : AbstractValidator<ProductsController.ProductRequest>
{
    public ProductRequestValidator()
    {
        RuleFor(request => request.Name).NotEmpty().MaximumLength(200);
        RuleFor(request => request.Price).GreaterThanOrEqualTo(0);
        RuleFor(request => request.QuantityInStock).GreaterThanOrEqualTo(0);
        RuleFor(request => request.CategoryId).GreaterThan(0);
        RuleFor(request => request.Description).MaximumLength(2000);
        RuleFor(request => request.Supplier).MaximumLength(200);
    }
}
