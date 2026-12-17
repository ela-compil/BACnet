using System.IO.BACnet.Serialize;
using System.Linq;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// An application-tagged BOOLEAN is a single octet: the value is carried in the length/value/type
/// field of the tag (X'10' = FALSE, X'11' = TRUE) and no content octets follow (ANSI/ASHRAE 135-2016
/// Clause 20.2.3). Inside a constructed value the decoder used to read that field as a length, so a
/// TRUE anywhere but in the first position swallowed the octet behind it.
/// </summary>
public class ConstructedBooleanTests
{
    private static BacnetValue[] DecodeConstructed(params byte[] packet)
    {
        var len = ASN1.bacapp_decode_application_data(null, packet, 0, packet.Length,
            BacnetObjectTypes.OBJECT_ANALOG_VALUE, BacnetPropertyIds.PROP_PRESENT_VALUE, out var value);

        Assert.Equal(packet.Length, len);
        return Assert.IsType<BacnetValue[]>(value.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Boolean_in_last_position_leaves_the_closing_tag_alone(bool expected)
    {
        // opening tag 0, Unsigned 7, BOOLEAN, closing tag 0
        var values = DecodeConstructed(0x0E, 0x21, 0x07, (byte)(expected ? 0x11 : 0x10), 0x0F);

        Assert.Equal(2, values.Length);
        Assert.Equal(7u, values[0].Value);
        Assert.Equal(BacnetApplicationTags.BACNET_APPLICATION_TAG_BOOLEAN, values[1].Tag);
        Assert.Equal(expected, values[1].Value);
    }

    [Fact]
    public void True_in_the_middle_does_not_swallow_the_next_element()
    {
        // opening tag 0, Unsigned 7, TRUE, Unsigned 9, TRUE, FALSE, closing tag 0
        var values = DecodeConstructed(0x0E, 0x21, 0x07, 0x11, 0x21, 0x09, 0x11, 0x10, 0x0F);

        Assert.Equal(new object[] { 7u, true, 9u, true, false }, values.Select(v => v.Value).ToArray());
    }

    [Fact]
    public void Context_tagged_boolean_keeps_its_content_octet()
    {
        // a context-tagged BOOLEAN does have one content octet: [1] with length 1, value 1
        var values = DecodeConstructed(0x0E, 0x21, 0x07, 0x19, 0x01, 0x0F);

        Assert.Equal(2, values.Length);
        Assert.Equal(BacnetApplicationTags.BACNET_APPLICATION_TAG_CONTEXT_SPECIFIC_ENCODED, values[1].Tag);
        Assert.Equal(new byte[] { 0x01 }, Assert.IsType<byte[]>(values[1].Value));
    }
}
