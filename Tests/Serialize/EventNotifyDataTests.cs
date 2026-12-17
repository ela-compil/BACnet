using System.IO.BACnet.Serialize;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// Decode tests for UnconfirmedEventNotification requests captured from a real device
/// (vendor 7) that reports EXTENDED (type 9) events with a mix of enumerated, bit string,
/// unsigned and octet string parameters. Ported from the legacy NUnit test project (2021)
/// and extended to check every decoded field against a hand-decoded reading of the frame.
/// </summary>
public class EventNotifyDataTests
{
    // Both captures start with the APDU header: 10 = Unconfirmed-Request, 03 = UnconfirmedEventNotification.
    private const int ServiceOffset = 2;

    // 09 00                   [0] processIdentifier = 0
    // 1c 02 00 00 04          [1] initiatingDeviceIdentifier = device,4
    // 2c 4f 80 01 31          [2] eventObjectIdentifier = proprietary type 318, instance 305
    // 3e 2e a4 79 08 11 02    [3] timeStamp { [2] dateTime { 2021-08-17 (Tue),
    //       b4 10 17 04 3d 2f 3f                                16:23:04.61 } }
    // 49 10                   [4] notificationClass = 16
    // 59 03                   [5] priority = 3
    // 69 09                   [6] eventType = extended
    // 7d 1d 00 ...            [7] messageText = UTF-8, 28 characters
    // 89 00                   [8] notifyType = alarm
    // 99 00                   [9] ackRequired = false
    // a9 00                  [10] fromState = normal
    // b9 02                  [11] toState = offnormal
    // ce 9e 09 07 19 03 2e   [12] eventValues { [9] extended { [0] vendorId = 7, [1] extendedEventType = 3,
    //                                                          [2] parameters {
    //   91 01                         enumerated 1
    //   82 04 80                      bit string 1000
    //   64 79 08 11 02                octet string (a BACnet date: 2021-08-17 Tue)
    //   64 10 17 04 3d                octet string (a BACnet time: 16:23:04.61)
    //   91 01                         enumerated 1
    //   22 75 30                      unsigned 30000
    //   64 79 08 11 02                octet string
    //   64 10 17 22 3d                octet string (16:23:34.61)
    // 2f 9f cf                    } } }
    private const string Capture1 =
        "100309001c020000042c4f8001313e2ea479081102b41017043d2f3f4910590369097d1d004156430931352f31090909416c61726d6f772064777573746f706e2e89009900a900b902ce9e090719032e91018204806479081102641017043d91012275306479081102641017223d2f9fcf";

    // Same event object as Capture1, 30 s later: timeStamp 16:23:34.62, fromState = offnormal,
    // toState = offnormal, parameters { enumerated 2, bit string 1000, octets 79081102,
    // octets 1017223e, enumerated 4, unsigned 0, octets 79081102, octets 1017223e }.
    private const string Capture2 =
        "100309001c020000042c4f8001313e2ea479081102b41017223e2f3f4910590369097d1d004156430931352f31090909416c61726d6f772064777573746f706e2e89009900a902b902ce9e090719032e91028204806479081102641017223e910421006479081102641017223e2f9fcf";

    private const string MessageText = "AVC\t15/1\t\t\tAlarmow dwustopn.";

    [Fact]
    public void DecodeEventNotifyData_capture_1_consumes_whole_request()
    {
        var buffer = Convert.FromHexString(Capture1);

        var len = Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out _);

        Assert.Equal(buffer.Length - ServiceOffset, len);
    }

    [Fact]
    public void DecodeEventNotifyData_capture_1_decodes_header()
    {
        var buffer = Convert.FromHexString(Capture1);

        Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out var data);

        AssertCommonHeader(data);
        Assert.Equal(BacnetTimestampTags.TIME_STAMP_DATETIME, data.timeStamp.Tag);
        Assert.Equal(new DateTime(2021, 8, 17, 16, 23, 4, 610), data.timeStamp.Time);
        Assert.Equal(BacnetEventStates.EVENT_STATE_NORMAL, data.fromState);
        Assert.Equal(BacnetEventStates.EVENT_STATE_OFFNORMAL, data.toState);
    }

    [Fact]
    public void DecodeEventNotifyData_capture_1_decodes_extended_parameters()
    {
        var buffer = Convert.FromHexString(Capture1);

        Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out var data);

        Assert.Equal(7u, data.extended_vendorId);
        Assert.Equal(3u, data.extended_eventType);
        AssertParameters(data.extended_parameters,
            1u,
            "1000",
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017043d"),
            1u,
            30000u,
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017223d"));
    }

    // Capture1 with an application-tagged BOOLEAN TRUE (X'11') added behind the first parameter. The
    // value sits in the tag itself (135-2016 20.2.3), so the bit string that follows must stay intact.
    [Fact]
    public void DecodeEventNotifyData_decodes_a_boolean_extended_parameter()
    {
        var buffer = Convert.FromHexString(Capture1.Replace("2e9101820480", "2e910111820480"));

        var len = Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out var data);

        Assert.Equal(buffer.Length - ServiceOffset, len);
        AssertParameters(data.extended_parameters,
            1u,
            true,
            "1000",
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017043d"),
            1u,
            30000u,
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017223d"));
    }

    [Fact]
    public void DecodeEventNotifyData_capture_2_consumes_whole_request()
    {
        var buffer = Convert.FromHexString(Capture2);

        var len = Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out _);

        Assert.Equal(buffer.Length - ServiceOffset, len);
    }

    [Fact]
    public void DecodeEventNotifyData_capture_2_decodes_header()
    {
        var buffer = Convert.FromHexString(Capture2);

        Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out var data);

        AssertCommonHeader(data);
        Assert.Equal(BacnetTimestampTags.TIME_STAMP_DATETIME, data.timeStamp.Tag);
        Assert.Equal(new DateTime(2021, 8, 17, 16, 23, 34, 620), data.timeStamp.Time);
        Assert.Equal(BacnetEventStates.EVENT_STATE_OFFNORMAL, data.fromState);
        Assert.Equal(BacnetEventStates.EVENT_STATE_OFFNORMAL, data.toState);
    }

    [Fact]
    public void DecodeEventNotifyData_capture_2_decodes_extended_parameters()
    {
        var buffer = Convert.FromHexString(Capture2);

        Services.DecodeEventNotifyData(buffer, ServiceOffset, buffer.Length, out var data);

        Assert.Equal(7u, data.extended_vendorId);
        Assert.Equal(3u, data.extended_eventType);
        AssertParameters(data.extended_parameters,
            2u,
            "1000",
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017223e"),
            4u,
            0u,
            Convert.FromHexString("79081102"),
            Convert.FromHexString("1017223e"));
    }

    private static void AssertCommonHeader(BacnetEventNotificationData data)
    {
        Assert.Equal(0u, data.processIdentifier);
        Assert.Equal(new BacnetObjectId(BacnetObjectTypes.OBJECT_DEVICE, 4), data.initiatingObjectIdentifier);
        Assert.Equal(new BacnetObjectId((BacnetObjectTypes)318, 305), data.eventObjectIdentifier);
        Assert.Equal(16u, data.notificationClass);
        Assert.Equal(3, data.priority);
        Assert.Equal(BacnetEventTypes.EVENT_EXTENDED, data.eventType);
        Assert.Equal(MessageText, data.messageText);
        Assert.Equal(BacnetNotifyTypes.NOTIFY_ALARM, data.notifyType);
        Assert.False(data.ackRequired);
    }

    /// <summary>
    /// Compares decoded extended parameters by kind: uint for enumerated and unsigned values,
    /// a bit string given as its ToString() form, and byte[] for octet strings.
    /// </summary>
    private static void AssertParameters(object[] actual, params object[] expected)
    {
        Assert.NotNull(actual);
        Assert.Equal(expected.Length, actual.Length);

        for (var i = 0; i < expected.Length; i++)
        {
            switch (expected[i])
            {
                case string bits:
                    var bitString = Assert.IsType<BacnetBitString>(actual[i]);
                    Assert.Equal(bits, bitString.ToString());
                    break;

                case byte[] octets:
                    Assert.Equal(octets, Assert.IsType<byte[]>(actual[i]));
                    break;

                default:
                    Assert.Equal(expected[i], actual[i]);
                    break;
            }
        }
    }
}
