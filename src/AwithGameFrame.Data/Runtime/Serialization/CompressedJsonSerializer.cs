using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using AwithGameFrame.Core.Logging;


namespace AwithGameFrame.Foundation.DataPersistence
{
    /// <summary>
    /// 压缩JSON序列化器
    /// 使用JSON+压缩的现代序列化方案，替代已弃用的BinaryFormatter
    /// 提供更好的性能、安全性和压缩效果
    /// </summary>
    public class CompressedJsonSerializer : ISerializer
    {
        private readonly SerializationConfig _config;

        /// <summary>获取此序列化器使用的序列化格式（Binary）。</summary>
        public SerializationFormat Format => SerializationFormat.Binary;
        /// <summary>获取此序列化器是否支持压缩（始终为 true）。</summary>
        public bool SupportsCompression => true;

        /// <summary>使用可选序列化配置创建压缩 JSON 序列化器实例。</summary>
        public CompressedJsonSerializer(SerializationConfig config = null)
        {
            _config = (config ?? new SerializationConfig()).CreateSnapshot(true);
        }

        /// <summary>将对象序列化为带版本头与可选 GZip 压缩的二进制字节数组。</summary>
        public Task<byte[]> SerializeAsync<T>(T obj)
        {
            try
            {
                if (obj == null)
                {
                    return Task.FromResult(Array.Empty<byte>());
                }

                var json = Newtonsoft.Json.JsonConvert.SerializeObject(obj, PortableJson.CreateSettings(_config));

                var bytes = Encoding.UTF8.GetBytes(json);

                // 如果启用压缩，进行GZip压缩
                if (_config.EnableCompression)
                {
                    bytes = CompressBytes(bytes);
                }

                // 添加版本头和压缩标志
                var result = CreateBinaryFormat(bytes, _config.EnableCompression);

                FrameworkLogger.Debug($"Binary序列化完成，大小: {result.Length} bytes", LogCategory.Core);
                return Task.FromResult(result);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Binary序列化失败: {ex.Message}", LogCategory.Core);
                throw;
            }
        }

        /// <summary>解析二进制头并在必要时解压缩后，将数据反序列化为指定类型对象。</summary>
        public Task<T> DeserializeAsync<T>(byte[] data)
        {
            try
            {
                if (data == null || data.Length == 0)
                {
                    return Task.FromResult(default(T));
                }

                // 解析二进制格式
                var (content, isCompressed, version) = ParseBinaryFormat(data);

                // 如果启用压缩，进行GZip解压缩
                if (isCompressed)
                {
                    content = DecompressBytes(content);
                }

                // 反序列化
                var json = Encoding.UTF8.GetString(content);
                var obj = version == 1 ? DeserializeLegacy<T>(json) : Newtonsoft.Json.JsonConvert.DeserializeObject<T>(json, PortableJson.CreateSettings(_config));

                FrameworkLogger.Debug($"Binary反序列化完成", LogCategory.Core);
                return Task.FromResult(obj);
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Binary反序列化失败: {ex.Message}", LogCategory.Core);
                throw;
            }
        }

        /// <summary>将对象序列化为二进制格式并编码为 Base64 字符串。</summary>
        public async Task<string> SerializeToStringAsync<T>(T obj)
        {
            try
            {
                if (obj == null)
                {
                    return string.Empty;
                }

                var bytes = await SerializeAsync(obj);
                var base64 = Convert.ToBase64String(bytes);

                FrameworkLogger.Debug($"Binary序列化为字符串完成，长度: {base64.Length} 字符", LogCategory.Core);
                return base64;
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Binary序列化为字符串失败: {ex.Message}", LogCategory.Core);
                throw;
            }
        }

        /// <summary>从 Base64 字符串解码并反序列化为指定类型对象。</summary>
        public async Task<T> DeserializeFromStringAsync<T>(string data)
        {
            try
            {
                if (string.IsNullOrEmpty(data))
                {
                    return default(T);
                }

                var bytes = Convert.FromBase64String(data);
                var obj = await DeserializeAsync<T>(bytes);

                FrameworkLogger.Debug($"Binary从字符串反序列化完成", LogCategory.Core);
                return obj;
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Binary从字符串反序列化失败: {ex.Message}", LogCategory.Core);
                throw;
            }
        }

        /// <summary>检查字节数组是否符合受支持的版本头和长度约束。</summary>
        public bool IsValidData(byte[] data)
        {
            try
            {
                if (data == null || data.Length < 9) // 版本、压缩标志与内容长度
                    return false;

                // 检查版本头
                var version = BitConverter.ToInt32(data, 0);
                if (version != 1 && version != 2) return false;

                var isCompressed = BitConverter.ToBoolean(data, 4);
                var contentLength = BitConverter.ToInt32(data, 5);

                if (contentLength <= 0 || contentLength != data.Length - 9)
                    return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>计算对象序列化后的字节长度。</summary>
        public async Task<int> GetSerializedSizeAsync<T>(T obj)
        {
            try
            {
                if (obj == null)
                {
                    return 0;
                }

                var bytes = await SerializeAsync(obj);
                return bytes.Length;
            }
            catch (Exception ex)
            {
                FrameworkLogger.Error($"Binary获取序列化大小失败: {ex.Message}", LogCategory.Core);
                return 0;
            }
        }

        #region 私有方法

        /// <summary>
        /// 创建二进制格式数据
        /// 格式: [版本(4字节)][压缩标志(1字节)][内容长度(4字节)][内容数据]
        /// </summary>
        /// <param name="content">内容数据</param>
        /// <param name="isCompressed">是否压缩</param>
        /// <returns>二进制格式数据</returns>
        private static byte[] CreateBinaryFormat(byte[] content, bool isCompressed)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            // 写入版本号
            writer.Write(2);

            // 写入压缩标志
            writer.Write(isCompressed);

            // 写入内容长度
            writer.Write(content.Length);

            // 写入内容数据
            writer.Write(content);

            return stream.ToArray();
        }

        /// <summary>
        /// 解析二进制格式数据
        /// </summary>
        /// <param name="data">二进制格式数据</param>
        /// <returns>内容数据和压缩标志</returns>
        private static (byte[] content, bool isCompressed, int version) ParseBinaryFormat(byte[] data)
        {
            using var stream = new MemoryStream(data);
            using var reader = new BinaryReader(stream);

            // 读取版本号
            var version = reader.ReadInt32();
            if (version != 1 && version != 2)
            {
                throw new InvalidDataException($"不支持的二进制格式版本: {version}");
            }

            // 读取压缩标志
            var isCompressed = reader.ReadBoolean();

            // 读取内容长度
            var contentLength = reader.ReadInt32();
            if (contentLength < 0 || contentLength != stream.Length - stream.Position)
                throw new InvalidDataException("Invalid binary JSON content length.");

            // 读取内容数据
            var content = reader.ReadBytes(contentLength);

            return (content, isCompressed, version);
        }

        // Version 1 wrote primitives with ToString() and strings without JSON escaping.
        // Preserve those semantics for existing saves; version 2 writes canonical JSON.
        private T DeserializeLegacy<T>(string json)
        {
            if (typeof(T) == typeof(string)) return (T)(object)json.Trim('"');
            if (typeof(T) == typeof(bool)) return (T)(object)bool.Parse(json);
            if (typeof(T) == typeof(int)) return (T)(object)int.Parse(json, CultureInfo.CurrentCulture);
            if (typeof(T) == typeof(long)) return (T)(object)long.Parse(json, CultureInfo.CurrentCulture);
            if (typeof(T) == typeof(ulong)) return (T)(object)ulong.Parse(json, CultureInfo.CurrentCulture);
            if (typeof(T) == typeof(float)) return (T)(object)float.Parse(json, CultureInfo.CurrentCulture);
            if (typeof(T) == typeof(double)) return (T)(object)double.Parse(json, CultureInfo.CurrentCulture);
            return Newtonsoft.Json.JsonConvert.DeserializeObject<T>(json, PortableJson.CreateSettings(_config));
        }

        /// <summary>
        /// 压缩字节数组
        /// </summary>
        /// <param name="data">原始数据</param>
        /// <returns>压缩后的数据</returns>
        private static byte[] CompressBytes(byte[] data)
        {
            if (data == null || data.Length == 0)
                return data;

            return FileStorageIO.Compress(data);
        }

        /// <summary>
        /// 解压缩字节数组
        /// </summary>
        /// <param name="compressedData">压缩的数据</param>
        /// <returns>解压缩后的数据</returns>
        private static byte[] DecompressBytes(byte[] compressedData)
        {
            if (compressedData == null || compressedData.Length == 0)
                return compressedData;

            return FileStorageIO.Decompress(compressedData);
        }

        #endregion
    }
}
