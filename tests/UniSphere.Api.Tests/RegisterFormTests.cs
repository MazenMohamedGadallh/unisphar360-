using System.ComponentModel.DataAnnotations;
using UniSphere.Api.Pages;
using Xunit;

namespace UniSphere.Api.Tests;

public class RegisterFormTests
{
    [Fact]
    public void Validate_FlagsRoleRulesEvenWhileOtherFieldsAreEmpty()
    {
        var form = new Register.RegisterForm { Role = "Doctor", Age = 20, Specialization = "" };
        var members = form.Validate(new ValidationContext(form)).SelectMany(r => r.MemberNames).ToList();
        Assert.Contains(nameof(form.Age), members);
        Assert.Contains(nameof(form.Specialization), members);
    }

    [Theory]
    [InlineData("01012345678", true)]
    [InlineData("+201012345678", true)]
    [InlineData("adadwd", false)]
    public void PhoneNumber_RejectsLetters(string phone, bool valid)
    {
        var form = new Register.RegisterForm { PhoneNumber = phone };
        var results = new List<ValidationResult>();
        Validator.TryValidateProperty(phone, new ValidationContext(form) { MemberName = nameof(form.PhoneNumber) }, results);
        Assert.Equal(valid, results.Count == 0);
    }
}
