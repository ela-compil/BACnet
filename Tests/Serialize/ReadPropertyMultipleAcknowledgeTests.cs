using System.Collections.Generic;
using System.IO.BACnet.Serialize;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// A property whose value is an empty list (Device_Address_Binding of a device
/// that has bound nothing, an empty Active_COV_Subscriptions, ...) is a normal
/// readPropertyMultiple result: an empty propertyValue [4] (135 §21). The
/// encoder looked at value[0] to tell a value from an error and threw
/// ArgumentOutOfRangeException, so the whole RPM-ACK - typically
/// "RPM ALL of the device object" - could not be encoded at all.
/// </summary>
public class ReadPropertyMultipleAcknowledgeTests
{
    private static readonly BacnetObjectId Device = new(BacnetObjectTypes.OBJECT_DEVICE, 1234);

    private static BacnetPropertyValue Property(BacnetPropertyIds id, IList<BacnetValue> value) => new()
    {
        property = new BacnetPropertyReference((uint)id, ASN1.BACNET_ARRAY_ALL),
        value = value
    };

    private static byte[] Encode(params BacnetPropertyValue[] properties)
    {
        var buffer = new EncodeBuffer();
        Services.EncodeReadPropertyMultipleAcknowledge(buffer,
            new[] { new BacnetReadAccessResult(Device, properties) });
        return buffer.ToArray();
    }

    [Fact]
    public void Empty_value_list_is_encoded_as_an_empty_property_value()
    {
        var bytes = Encode(Property(BacnetPropertyIds.PROP_DEVICE_ADDRESS_BINDING, new List<BacnetValue>()));

        // [0] device,1234  [1]{ [2] 30 (device-address-binding) [4]{ } }
        Assert.Equal(new byte[] { 0x0C, 0x02, 0x00, 0x04, 0xD2, 0x1E, 0x29, 0x1E, 0x4E, 0x4F, 0x1F }, bytes);
    }

    [Fact]
    public void Null_value_is_encoded_as_an_empty_property_value()
    {
        Assert.Equal(
            Encode(Property(BacnetPropertyIds.PROP_DEVICE_ADDRESS_BINDING, new List<BacnetValue>())),
            Encode(Property(BacnetPropertyIds.PROP_DEVICE_ADDRESS_BINDING, null)));
    }

    [Fact]
    public void Empty_list_next_to_other_properties_round_trips()
    {
        var bytes = Encode(
            Property(BacnetPropertyIds.PROP_DEVICE_ADDRESS_BINDING, new List<BacnetValue>()),
            Property(BacnetPropertyIds.PROP_OBJECT_NAME,
                new List<BacnetValue> { new(BacnetApplicationTags.BACNET_APPLICATION_TAG_CHARACTER_STRING, "dev") }));

        Assert.True(Services.DecodeReadPropertyMultipleAcknowledge(null, bytes, 0, bytes.Length, out var results) > 0);
        var properties = Assert.Single(results).values;
        Assert.Equal(2, properties.Count);
        Assert.Empty(properties[0].value);
        Assert.Equal("dev", Assert.Single(properties[1].value).Value);
    }
}
