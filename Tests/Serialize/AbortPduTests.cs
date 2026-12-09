using System.IO.BACnet.Serialize;
using System.IO.BACnet.Tests.Support;
using System.Linq;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// Bit 0 of the Abort PDU type octet is the 'server' flag (135 §20.1.9): 1 when
/// the server aborts a transaction. Every abort this library sends answers a
/// confirmed request it received, so it is a server abort - 0x71, not 0x70.
/// Stacks that match an abort to an outstanding request by the flag (BACpypes3,
/// for example) dropped ours and waited for the APDU timeout instead.
/// </summary>
public class AbortPduTests
{
    private static readonly BacnetAddress Requester = new(BacnetAddressTypes.IP, "10.0.0.2:47808");

    private static byte[] Apdu(byte[] frame)
    {
        var npduLen = NPDU.Decode(frame, 0, out _, out _, out _, out _, out _, out _);
        return frame.Skip(npduLen).ToArray();
    }

    [Fact]
    public void SendAbort_sets_the_server_flag()
    {
        var transport = new RecordingTransport();
        var client = new BacnetClient(transport);

        client.SendAbort(Requester, 7, BacnetAbortReason.SEGMENTATION_NOT_SUPPORTED);

        // [type|SRV][invoke-id][reason]
        Assert.Equal(new byte[] { 0x71, 0x07, 0x04 }, Apdu(Assert.Single(transport.Sent).Frame));
    }

    [Fact]
    public void Abort_for_an_undecodable_request_sets_the_server_flag()
    {
        var transport = new RecordingTransport();
        var client = new BacnetClient(transport);
        client.OnWritePropertyRequest += (sender, adr, invokeId, objectId, value, maxSegments) => { };
        client.Start();

        var request = new EncodeBuffer(new byte[64], 0);
        NPDU.Encode(request, BacnetNpduControls.PriorityNormalMessage | BacnetNpduControls.ExpectingReply, null);
        APDU.EncodeConfirmedServiceRequest(request, BacnetPduTypes.PDU_TYPE_CONFIRMED_SERVICE_REQUEST,
            BacnetConfirmedServices.SERVICE_CONFIRMED_WRITE_PROPERTY,
            BacnetMaxSegments.MAX_SEG0, BacnetMaxAdpu.MAX_APDU1476, 9);
        request.Add(0xFF); // not a WriteProperty request

        transport.Receive(request.ToArray(), new BacnetAddress(Requester.type, Requester.ToString()));

        Assert.Equal(new byte[] { 0x71, 0x09, (byte)BacnetAbortReason.OTHER },
            Apdu(Assert.Single(transport.Sent).Frame));
    }
}
