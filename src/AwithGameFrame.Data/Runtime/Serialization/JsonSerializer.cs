using System;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>Portable JSON with support for public fields, properties, and existing Unity JSON data.</summary>
    public sealed class JsonSerializer : ISerializer
    {
        private readonly JsonSerializerSettings settings;
        /// <summary>Gets the serialization format implemented by this serializer (JSON).</summary>
        public SerializationFormat Format => SerializationFormat.Json;
        /// <summary>Gets whether this serializer supports payload compression (always false).</summary>
        public bool SupportsCompression => false;

        /// <summary>Creates a JSON serializer with optional serialization settings.</summary>
        public JsonSerializer(SerializationConfig config = null)
        {
            config = (config ?? new SerializationConfig()).CreateSnapshot(false);
            settings = PortableJson.CreateSettings(config);
        }

        /// <summary>Serializes an object to UTF-8 encoded JSON bytes.</summary>
        public Task<byte[]> SerializeAsync<T>(T obj) => Task.FromResult(Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(obj, settings)));
        /// <summary>Deserializes an object from UTF-8 JSON bytes or a legacy version-1 binary envelope.</summary>
        public Task<T> DeserializeAsync<T>(byte[] data)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (IsLegacyEnvelope(data)) return new CompressedJsonSerializer().DeserializeAsync<T>(data);
            return DeserializeFromStringAsync<T>(Encoding.UTF8.GetString(data));
        }
        /// <summary>Serializes an object to a JSON string.</summary>
        public Task<string> SerializeToStringAsync<T>(T obj) => Task.FromResult(JsonConvert.SerializeObject(obj, settings));
        /// <summary>Deserializes an object from a JSON string or a Base64-encoded legacy version-1 binary envelope.</summary>
        public Task<T> DeserializeFromStringAsync<T>(string json)
        {
            try { return Task.FromResult(JsonConvert.DeserializeObject<T>(json, settings)); }
            catch (JsonException)
            {
                byte[] legacyData = null;
                try { legacyData = Convert.FromBase64String(json); }
                catch (FormatException) { }
                if (IsLegacyEnvelope(legacyData)) return new CompressedJsonSerializer().DeserializeAsync<T>(legacyData);
                throw;
            }
        }
        /// <summary>Checks whether the byte array contains valid JSON or a recognized legacy version-1 binary envelope.</summary>
        public bool IsValidData(byte[] data)
        {
            if (data == null || data.Length == 0) return false;
            if (IsLegacyEnvelope(data)) return true;
            try { Newtonsoft.Json.Linq.JToken.Parse(Encoding.UTF8.GetString(data)); return true; }
            catch (JsonException) { return false; }
        }
        /// <summary>Returns the UTF-8 byte length of the serialized object.</summary>
        public async Task<int> GetSerializedSizeAsync<T>(T obj) => (await SerializeAsync(obj)).Length;

        // The old Json factory returned the version-1 binary codec. Only recognize its
        // complete envelope signature; all newly written Json data remains plain JSON.
        private static bool IsLegacyEnvelope(byte[] data)
        {
            return data != null && data.Length >= 9 && BitConverter.ToInt32(data, 0) == 1
                && data[4] <= 1 && BitConverter.ToInt32(data, 5) == data.Length - 9;
        }
    }
}
