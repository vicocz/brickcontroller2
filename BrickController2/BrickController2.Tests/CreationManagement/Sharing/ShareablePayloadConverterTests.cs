using BrickController2.CreationManagement.Sharing;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace BrickController2.Tests.CreationManagement.Sharing;

public class ShareablePayloadConverterTests
{
    // size of the GZip trailer: CRC-32 (4 bytes) followed by the uncompressed length (4 bytes)
    private const int TrailerSize = 8;

    private static readonly JsonSerializerSettings Settings = new();

    [Fact]
    public void Write_LargePayload_ContainsCompleteGZipTrailer()
    {
        var model = new TestModel { Name = new string('a', 2000) };
        var expectedJson = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(model, Settings));

        var gzip = ReadPayloadBytes(Serialize(model));

        // the trailer is read directly, because GZipStream tolerates a missing trailer
        var trailer = gzip.AsSpan(gzip.Length - TrailerSize);
        Assert.Equal(Crc32Of(expectedJson), BitConverter.ToUInt32(trailer[..4]));
        Assert.Equal((uint)expectedJson.Length, BitConverter.ToUInt32(trailer[4..]));
    }

    [Fact]
    public void RoundTrip_LargePayload_ReturnsSameModel()
    {
        var model = new TestModel { Name = new string('b', 2000) };

        var result = Deserialize(Serialize(model));

        Assert.Equal(model.Name, result.Payload.Name);
    }

    [Fact]
    public void Read_LegacyPayloadWithoutTrailer_IsImported()
    {
        var model = new TestModel { Name = new string('c', 2000) };
        var legacy = Convert.ToBase64String(CompressWithFlushOnly(JsonConvert.SerializeObject(model, Settings)));
        var json = $"{{\"ct\":\"{TestModel.Type}\",\"p\":\"{legacy}\"}}";

        var result = Deserialize(json);

        Assert.Equal(model.Name, result.Payload.Name);
    }

    [Fact]
    public void Write_PayloadBelowLimit_IsPlainJson()
    {
        var json = Serialize(CreateModelWithJsonLength(1023));

        Assert.Equal(JTokenType.Object, JObject.Parse(json)["p"]!.Type);
    }

    [Fact]
    public void Write_PayloadAtLimit_IsCompressed()
    {
        var json = Serialize(CreateModelWithJsonLength(1024));

        Assert.Equal(JTokenType.String, JObject.Parse(json)["p"]!.Type);
    }

    /// <summary>
    /// Creates a model whose serialized JSON has exactly the requested number of characters.
    /// </summary>
    private static TestModel CreateModelWithJsonLength(int length)
    {
        var overhead = JsonConvert.SerializeObject(new TestModel { Name = string.Empty }, Settings).Length;
        var model = new TestModel { Name = new string('x', length - overhead) };
        Assert.Equal(length, JsonConvert.SerializeObject(model, Settings).Length);
        return model;
    }

    private static string Serialize(TestModel model)
        => JsonConvert.SerializeObject(new ShareablePayload<TestModel>(model), new ShareablePayloadConverter<TestModel>(Settings));

    private static ShareablePayload<TestModel> Deserialize(string json)
        => JsonConvert.DeserializeObject<ShareablePayload<TestModel>>(json, new ShareablePayloadConverter<TestModel>(Settings))!;

    /// <summary>
    /// Compresses like the old writer did: flush only, the stream is never closed, so no trailer is written.
    /// </summary>
    private static byte[] CompressWithFlushOnly(string json)
    {
        using var output = new MemoryStream();
        using var zip = new GZipStream(output, CompressionMode.Compress);
        zip.Write(Encoding.UTF8.GetBytes(json));
        zip.Flush();
        return output.ToArray();
    }

    /// <summary>
    /// Extracts the base64 decoded GZip bytes from a serialized payload.
    /// </summary>
    private static byte[] ReadPayloadBytes(string json)
        => Convert.FromBase64String((string)JObject.Parse(json)["p"]!);

    /// <summary>
    /// Bitwise CRC-32 (IEEE, reflected) as used by GZip; avoids an extra NuGet dependency.
    /// </summary>
    private static uint Crc32Of(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
    }

    private sealed class TestModel : IShareable
    {
        public static string Type => "test";

        public string Name { get; set; } = string.Empty;
    }
}
