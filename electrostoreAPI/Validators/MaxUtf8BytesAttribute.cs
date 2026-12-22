using System.ComponentModel.DataAnnotations;
using System.Text;

namespace ElectrostoreAPI.Validators;

/// <summary>
/// Limits the size of a string in UTF-8 bytes. Unlike <see cref="MaxLengthAttribute"/>, which counts characters,
/// an accented letter counts for 2 bytes and an emoji for 4.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, AllowMultiple = false)]
public class MaxUtf8BytesAttribute : ValidationAttribute
{
    public int MaxBytes { get; }

    public MaxUtf8BytesAttribute(int maxBytes)
    {
        MaxBytes = maxBytes;
    }

    public override bool IsValid(object? value)
    {
        return value is not string strValue || Encoding.UTF8.GetByteCount(strValue) <= MaxBytes;
    }

    public override string FormatErrorMessage(string name)
    {
        return string.Format(ErrorMessageString, name, MaxBytes);
    }
}
