using System.IO.BACnet.Serialize;
using System.IO.BACnet.Tests.Support;
using System.Linq;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// A requester that does not accept segmented responses must never receive a
/// ComplexACK larger than its max-APDU-length-accepted (135 §5.2.1.2). When the
/// answer does not fit, the server aborts with segmentation-not-supported.
/// Before, the size check of an unsegmented answer used only our own transport
/// limit, so a 206-byte requester got a 1000-byte ComplexACK.
/// </summary>
public class BacnetClientUnsegmentedResponseTests
{
    private static readonly BacnetObjectId TestObject = new(BacnetObjectTypes.OBJECT_DEVICE, 1234);
    private static readonly BacnetAddress Requester = new(BacnetAddressTypes.IP, "10.0.0.2:47808");

    private static byte[] ReadPropertyRequest(BacnetMaxAdpu maxApdu)
    {
        var request = new EncodeBuffer(new byte[64], 0);
        NPDU.Encode(request, BacnetNpduControls.PriorityNormalMessage | BacnetNpduControls.ExpectingReply, null);
        // no SEGMENTED_RESPONSE_ACCEPTED, max-segments 0
        APDU.EncodeConfirmedServiceRequest(request,
            BacnetPduTypes.PDU_TYPE_CONFIRMED_SERVICE_REQUEST,
            BacnetConfirmedServices.SERVICE_CONFIRMED_READ_PROPERTY,
            BacnetMaxSegments.MAX_SEG0, maxApdu, 1);
        Services.EncodeReadProperty(request, TestObject, (uint)BacnetPropertyIds.PROP_DESCRIPTION);
        return request.ToArray();
    }

    private static RecordingTransport RespondWith(BacnetMaxAdpu requesterMaxApdu, int payloadLength)
    {
        var transport = new RecordingTransport();
        var client = new BacnetClient(transport);
        client.OnReadPropertyRequest += (sender, adr, invokeId, objectId, property, maxSegments) =>
        {
            var value = new BacnetValue(BacnetApplicationTags.BACNET_APPLICATION_TAG_CHARACTER_STRING,
                new string('x', payloadLength));
            sender.ReadPropertyResponse(adr, invokeId, sender.GetSegmentBuffer(maxSegments), objectId, property,
                new[] { value });
        };
        client.Start();

        transport.Receive(ReadPropertyRequest(requesterMaxApdu), new BacnetAddress(Requester.type, Requester.ToString()));
        return transport;
    }

    private static (BacnetPduTypes Type, byte[] Apdu) SingleApdu(RecordingTransport transport)
    {
        var frame = Assert.Single(transport.Sent).Frame;
        var npduLen = NPDU.Decode(frame, 0, out _, out _, out _, out _, out _, out _);
        return ((BacnetPduTypes)frame[npduLen], frame.Skip(npduLen).ToArray());
    }

    [Fact]
    public void Answer_larger_than_the_requester_accepts_is_aborted()
    {
        var transport = RespondWith(BacnetMaxAdpu.MAX_APDU206, 1000);

        var (type, apdu) = SingleApdu(transport);
        Assert.Equal(BacnetPduTypes.PDU_TYPE_ABORT, type & BacnetPduTypes.PDU_TYPE_MASK);
        Assert.Equal((byte)BacnetAbortReason.SEGMENTATION_NOT_SUPPORTED, apdu[2]);
    }

    [Fact]
    public void Answer_that_fits_the_requester_is_sent_unsegmented()
    {
        var transport = RespondWith(BacnetMaxAdpu.MAX_APDU206, 100);

        var (type, apdu) = SingleApdu(transport);
        Assert.Equal(BacnetPduTypes.PDU_TYPE_COMPLEX_ACK, type & BacnetPduTypes.PDU_TYPE_MASK);
        Assert.Equal(0, (byte)(type & BacnetPduTypes.SEGMENTED_MESSAGE));
        Assert.InRange(apdu.Length, 1, 206);
    }

    [Fact]
    public void Requester_with_a_large_max_apdu_still_gets_the_whole_answer()
    {
        var transport = RespondWith(BacnetMaxAdpu.MAX_APDU1476, 1000);

        var (type, apdu) = SingleApdu(transport);
        Assert.Equal(BacnetPduTypes.PDU_TYPE_COMPLEX_ACK, type & BacnetPduTypes.PDU_TYPE_MASK);
        Assert.InRange(apdu.Length, 1001, 1476);
    }
}
