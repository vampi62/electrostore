using ElectrostoreAPI.Dto;
using System.ComponentModel.DataAnnotations;
using Xunit;

namespace ElectrostoreAPI.Tests.DTO;

public class StoreDtoMqttNameTests
{
    private static List<ValidationResult> Validate(object dto)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true);
        return results;
    }

    private static CreateStoreDto Create(string mqttName) => new()
    {
        name_store = "store",
        xlength_store = 1,
        ylength_store = 1,
        mqtt_name_store = mqttName
    };

    [Theory]
    [InlineData("store-mqtt")]
    [InlineData("store_1.a")]
    [InlineData("S1")]
    [InlineData("1")]
    public void Create_ShouldAcceptSafeMqttNames(string name)
    {
        Assert.DoesNotContain(Validate(Create(name)), r => r.MemberNames.Contains(nameof(CreateStoreDto.mqtt_name_store)));
    }

    // '+', '#', '/' would let a store user widen its own ACL pattern (electrostore/%u/...),
    // ':' breaks the mosquitto passwd file format, the others are shell metacharacters or unsafe for a topic level.
    [Theory]
    [InlineData("a+b")]
    [InlineData("+")]
    [InlineData("#")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("a b")]
    [InlineData("a;b")]
    [InlineData("$(id)")]
    [InlineData("$SYS")]
    [InlineData("-D")]
    [InlineData(".a")]
    [InlineData("é")]
    public void Create_ShouldRejectUnsafeMqttNames(string name)
    {
        Assert.Contains(Validate(Create(name)), r => r.MemberNames.Contains(nameof(CreateStoreDto.mqtt_name_store)));
    }

    [Fact]
    public void Update_ShouldAllowNullMqttName_AndRejectUnsafeOne()
    {
        Assert.DoesNotContain(Validate(new UpdateStoreDto { mqtt_name_store = null }), r => r.MemberNames.Contains(nameof(UpdateStoreDto.mqtt_name_store)));
        Assert.Contains(Validate(new UpdateStoreDto { mqtt_name_store = "a/b" }), r => r.MemberNames.Contains(nameof(UpdateStoreDto.mqtt_name_store)));
        Assert.DoesNotContain(Validate(new UpdateStoreDto { mqtt_name_store = "renamed-mqtt" }), r => r.MemberNames.Contains(nameof(UpdateStoreDto.mqtt_name_store)));
    }
}
