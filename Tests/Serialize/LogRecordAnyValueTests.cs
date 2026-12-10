using System.Collections.Generic;
using System.IO.BACnet.Serialize;
using System.Linq;
using Xunit;

namespace System.IO.BACnet.Tests;

/// <summary>
/// The any-value [10] choice of a log datum (135-2016 clause 21, BACnetLogRecord) carries
/// "the data values and datatypes read from the monitored object and property" (12.25.14): an
/// ABSTRACT-SYNTAX.&amp;Type, the complete tagged encoding of that value (20.2.19), so it decodes like
/// the value of a ReadProperty-ACK - a list of <see cref="BacnetValue"/>s with their datatypes.
/// Decoding it threw a NotImplementedException, so nothing after the first such record of a trend
/// log could be read (#240).
/// The list shape, the empty list for an empty any-value, the -1 for malformed content and the
/// rejection of what cannot be encoded are the library's choices; the spec requires the datatypes to
/// be kept and the record to stay parseable whatever the content (20.2.20).
/// </summary>
public class LogRecordAnyValueTests
{
    // timestamp [0]{Date,Time}, logDatum [1]{any-value [10]{Double 13.0}}, statusFlags [2]:
    // the record from #240, as captured from a device
    private static readonly byte[] WireRecord =
    {
        0x0E, 0xA4, 126, 8, 7, 5, 0xB4, 8, 13, 46, 88, 0x0F,   // 2026-08-07 (Friday) 08:13:46.88
        0x1E, 0xAE,                                            // [1] { [10] {
        0x55, 0x08, 0x40, 0x2A, 0, 0, 0, 0, 0, 0,               //   Double 13.0
        0xAF, 0x1F,                                            // }[10] }[1]
        0x2A, 0x04, 0x00                                       // status {f,f,f,f}
    };

    private static readonly DateTime Stamp = new(2026, 8, 7, 8, 13, 46, 880);

    /// <summary>A log record like <see cref="WireRecord"/> with the given any-value content.</summary>
    private static byte[] Record(params byte[] anyValueContent) =>
        WireRecord.Take(14).Concat(anyValueContent).Concat(WireRecord.Skip(24)).ToArray();

    private static byte[] Hex(string hex) => Convert.FromHexString(hex.Replace(" ", ""));

    /// <summary>Decodes a whole record and returns the values of its any-value datum.</summary>
    private static IList<BacnetValue> DecodeAnyValue(byte[] record)
    {
        var len = Services.DecodeLogRecord(record, 0, record.Length, 1, out var records);

        Assert.Equal(record.Length, len);
        var decoded = Assert.Single(records);
        Assert.Equal(BacnetTrendLogValueType.TL_TYPE_ANY, decoded.type);
        Assert.Equal(Stamp, decoded.timestamp);
        return Assert.IsAssignableFrom<IList<BacnetValue>>(decoded.Value);
    }

    private static byte[] Encode(object value)
    {
        var buffer = new EncodeBuffer();
        Services.EncodeLogRecord(buffer, new BacnetLogRecord(BacnetTrendLogValueType.TL_TYPE_ANY, value, Stamp, 0));
        return buffer.ToArray();
    }

    [Fact]
    public void A_double_wrapped_in_any_value_decodes_with_its_datatype()
    {
        var value = Assert.Single(DecodeAnyValue(WireRecord));

        Assert.Equal(BacnetApplicationTags.BACNET_APPLICATION_TAG_DOUBLE, value.Tag);
        Assert.Equal(13.0, value.Value);
    }

    [Fact]
    public void GetValue_reads_a_single_any_value_like_the_other_log_datums()
    {
        Services.DecodeLogRecord(WireRecord, 0, WireRecord.Length, 1, out var records);

        Assert.Equal(13.0, records[0].GetValue<double>());
    }

    [Fact]
    public void A_double_in_any_value_encodes_to_the_captured_bytes()
    {
        // the encoder always writes the (optional) status flags, as the captured record has them
        Assert.Equal(WireRecord, Encode(new[] { new BacnetValue(13.0) }));
    }

    [Fact]
    public void A_single_bacnet_value_encodes_like_a_list_of_one()
    {
        Assert.Equal(WireRecord, Encode(new BacnetValue(13.0)));
    }

    [Fact]
    public void A_value_that_is_not_a_bacnet_value_is_not_encoded_as_any_value()
    {
        // an ABSTRACT-SYNTAX.&Type needs a datatype to be encoded by (20.2.19); like ReadProperty and
        // WriteProperty values, any-value takes BacnetValues rather than guessing it from a CLR type
        Assert.Throws<ArgumentException>(() => Encode(13.0));
    }

    [Fact]
    public void The_record_after_an_any_value_record_decodes_too()
    {
        var range = WireRecord.Concat(WireRecord).ToArray();
        var first = Services.DecodeLogRecord(range, 0, range.Length, 1, out _);

        // callers pass either the length left from the offset or the whole buffer length
        Assert.Equal(WireRecord.Length, Services.DecodeLogRecord(range, first, range.Length - first, 1, out var left));
        Assert.Equal(WireRecord.Length, Services.DecodeLogRecord(range, first, range.Length, 1, out var whole));
        Assert.Equal(13.0, left[0].GetValue<double>());
        Assert.Equal(13.0, whole[0].GetValue<double>());
    }

    /// <summary>
    /// Application-tagged content (20.2.2 - 20.2.14); every value must keep its datatype, so that
    /// e.g. an Enumerated is not read as an Unsigned and a Date not as a Time, and encode back to the
    /// same octets.
    /// </summary>
    public static TheoryData<string, BacnetApplicationTags> ApplicationValues => new()
    {
        { "00", BacnetApplicationTags.BACNET_APPLICATION_TAG_NULL },
        { "11", BacnetApplicationTags.BACNET_APPLICATION_TAG_BOOLEAN },
        { "2103", BacnetApplicationTags.BACNET_APPLICATION_TAG_UNSIGNED_INT },
        { "21af", BacnetApplicationTags.BACNET_APPLICATION_TAG_UNSIGNED_INT }, // 175: a closing-[10] octet as data
        { "31fd", BacnetApplicationTags.BACNET_APPLICATION_TAG_SIGNED_INT },
        { "443fc00000", BacnetApplicationTags.BACNET_APPLICATION_TAG_REAL },
        { "60", BacnetApplicationTags.BACNET_APPLICATION_TAG_OCTET_STRING }, // empty
        { "63010203", BacnetApplicationTags.BACNET_APPLICATION_TAG_OCTET_STRING },
        { "62af1f", BacnetApplicationTags.BACNET_APPLICATION_TAG_OCTET_STRING }, // closing-tag octets as data
        { "6505 0102030405", BacnetApplicationTags.BACNET_APPLICATION_TAG_OCTET_STRING }, // extended length
        { "7300 6f6e", BacnetApplicationTags.BACNET_APPLICATION_TAG_CHARACTER_STRING }, // UTF-8 "on"
        { "8204a0", BacnetApplicationTags.BACNET_APPLICATION_TAG_BIT_STRING },
        { "9103", BacnetApplicationTags.BACNET_APPLICATION_TAG_ENUMERATED },
        { "a47e080705", BacnetApplicationTags.BACNET_APPLICATION_TAG_DATE },
        { "b4080d2e58", BacnetApplicationTags.BACNET_APPLICATION_TAG_TIME },
        { "c400800001", BacnetApplicationTags.BACNET_APPLICATION_TAG_OBJECT_ID }, // analog-value 1
    };

    [Theory]
    [MemberData(nameof(ApplicationValues))]
    public void An_application_value_keeps_its_datatype_through_any_value(string hex, BacnetApplicationTags tag)
    {
        var wire = Record(Hex(hex));

        var value = Assert.Single(DecodeAnyValue(wire));

        Assert.Equal(tag, value.Tag);
        Assert.Equal(wire, Encode(new[] { value }));
    }

    [Fact]
    public void Several_values_decode_in_order_and_encode_back()
    {
        // a BACnetDateTime is two application-tagged values, Date then Time (20.2.16)
        var wire = Record(Hex("a47e080705" + "b4080d2e58"));

        var values = DecodeAnyValue(wire);

        Assert.Equal(
            new[] { BacnetApplicationTags.BACNET_APPLICATION_TAG_DATE, BacnetApplicationTags.BACNET_APPLICATION_TAG_TIME },
            values.Select(v => v.Tag));
        Assert.Equal(wire, Encode(values));
    }

    [Fact]
    public void An_empty_any_value_decodes_as_an_empty_list_not_as_a_null()
    {
        // a constructed encoding may hold zero elements (20.2.1.3.2)
        var wire = Record();

        Assert.Empty(DecodeAnyValue(wire));
        Assert.Equal(wire, Encode(new List<BacnetValue>()));
        // an application Null is a value, an empty any-value is none
        Assert.Single(DecodeAnyValue(Record(0x00)));
    }

    /// <summary>
    /// Content of SEQUENCE and CHOICE datatypes may carry context tags, primitive or constructed
    /// (20.2.1.5, 20.2.1.3.2): it must not stop the decoding of the record, nor of the records after
    /// it - the stream stays parseable without knowing the datatype (20.2.20).
    /// </summary>
    public static TheoryData<string> ContextTaggedContent => new()
    {
        "0c3fc00000",                       // [0] REAL 1.5: the float-scale choice of a BACnetScale
        "2ea47e080705b4080d2e582f",         // [2] { Date Time }: the datetime choice of a BACnetTimeStamp
        "fe2f a47e080705b4080d2e58 ff2f",   // [47] { Date Time }: extended opening and closing tag
        "ae2105af",                         // [10] { Unsigned 5 }: synthetic - a nested [10] must not end the any-value
    };

    [Theory]
    [MemberData(nameof(ContextTaggedContent))]
    public void Context_tagged_content_of_any_value_decodes_and_does_not_stop_the_log(string hex)
    {
        var record = Record(Hex(hex));
        var range = record.Concat(WireRecord).ToArray();

        Assert.NotEmpty(DecodeAnyValue(record));
        var first = Services.DecodeLogRecord(range, 0, range.Length, 1, out _);
        Assert.Equal(record.Length, first);
        Assert.Equal(WireRecord.Length, Services.DecodeLogRecord(range, first, range.Length, 1, out var next));
        Assert.Equal(13.0, next[0].GetValue<double>());
    }

    [Fact]
    public void Context_tagged_content_is_not_encoded_back_as_corrupt_bytes()
    {
        // the generic decoder keeps context-tagged content without the means to rebuild its tags, so
        // encoding it back must fail loudly rather than write a malformed any-value (a library limit)
        var values = DecodeAnyValue(Record(Hex("0c3fc00000")));

        Assert.Throws<ArgumentException>(() => Encode(values));
    }

    [Fact]
    public void Content_the_value_decoder_cannot_read_is_kept_and_does_not_stop_the_log()
    {
        // a bit string of 128 bits (20.2.10): valid, but longer than the decoder reads (15 octets)
        var element = Hex("8511 00" + string.Concat(Enumerable.Repeat("ff", 16)));
        var record = Record(element);
        var range = record.Concat(WireRecord).ToArray();

        var value = Assert.Single(DecodeAnyValue(record));
        Assert.Equal(BacnetApplicationTags.BACNET_APPLICATION_TAG_CONTEXT_SPECIFIC_ENCODED, value.Tag);
        Assert.Equal(element, value.Value);
        Assert.Equal(WireRecord.Length, Services.DecodeLogRecord(range, record.Length, range.Length, 1, out _));
    }

    /// <summary>
    /// Tags whose content cannot be framed with certainty; rejecting the record is the library's
    /// choice, as misframing it would misread every record after it.
    /// </summary>
    public static TheoryData<string> InvalidTags => new()
    {
        // application tags 13..15 are reserved for ASHRAE (20.2.1.4) and have no defined encoding;
        // its 2 octets read like an Unsigned 5, so a decoder that skips only the tag misreads them
        "d22105",
        "433fc000",         // a Real of 3 octets: a Real is 4 (20.2.6)
        "70",               // a character string without its character set octet (20.2.9)
        "80",               // a bit string without its initial octet (20.2.10)
        "65ff7ffffff0",     // an octet string of almost 2^31 octets: past the buffer, and its offset overflows
    };

    [Theory]
    [MemberData(nameof(InvalidTags))]
    public void Any_value_with_an_invalid_tag_is_rejected(string hex)
    {
        var record = Record(Hex(hex));

        Assert.Equal(-1, Services.DecodeLogRecord(record, 0, record.Length, 1, out _));
    }

    /// <summary>Every opening tag needs a closing tag of the same number, nested inside (20.2.1.3.2).</summary>
    public static TheoryData<string> MalformedNesting => new()
    {
        // [10] { [2] { Unsigned 5 }[10] - the [2] is never closed
        "0ea47e080705b4080d2e580f" + "1eae" + "2e2105" + "af1f" + "2a0400",
        // [10] { [3] { Unsigned 5 }[4] }[10] - closed with the wrong number
        "0ea47e080705b4080d2e580f" + "1eae" + "3e21054f" + "af1f" + "2a0400",
        // [1] { [10] { Unsigned 5 }[1] }[1] - the [10] is closed with the number of the [1]
        "0ea47e080705b4080d2e580f" + "1eae" + "2105" + "1f1f" + "2a0400",
    };

    [Theory]
    [MemberData(nameof(MalformedNesting))]
    public void Any_value_with_unbalanced_tags_is_rejected(string hex)
    {
        var record = Hex(hex);

        Assert.Equal(-1, Services.DecodeLogRecord(record, 0, record.Length, 1, out _));
    }

    [Fact]
    public void Any_value_without_closing_tag_is_rejected()
    {
        var truncated = WireRecord.Take(24).ToArray(); // ends after the Double

        Assert.Equal(-1, Services.DecodeLogRecord(truncated, 0, truncated.Length, 1, out _));
    }

    [Fact]
    public void A_truncated_any_value_after_another_record_is_rejected_within_the_buffer()
    {
        // the length passed is the whole buffer's, as callers do: the decoder must stay inside it
        var range = WireRecord.Concat(WireRecord.Take(24)).ToArray();

        Assert.Equal(-1, Services.DecodeLogRecord(range, WireRecord.Length, range.Length, 1, out _));
    }
}
