using System;
using System.Collections.Generic;

namespace AwithGameFrame.Extensions.Localization
{
    /// <summary>
    /// 本地化条目
    /// </summary>
    [Serializable]
    public struct LocalizationEntry
    {
        /// <summary>本地化键</summary>
        public string Key;
        /// <summary>当前语言对应的文本值</summary>
        public string Value;
    }

    /// <summary>
    /// 可由任意宿主加载的本地化数据。
    /// </summary>
    [Serializable]
    public class LocalizationDataset
    {
        /// <summary>该数据集对应的语言区域代码。</summary>
        public string LanguageCode;
        /// <summary>该语言下的本地化键值对条目列表。</summary>
        public List<LocalizationEntry> Entries = new List<LocalizationEntry>();
    }

    /// <summary>宿主提供数据加载，不在通用模块中读取引擎资源。</summary>
    public interface ILocalizationSource
    {
        /// <summary>从指定路径加载单个本地化数据集。</summary>
        LocalizationDataset Load(string path);
        /// <summary>加载宿主提供的全部本地化数据集。</summary>
        IEnumerable<LocalizationDataset> LoadAll();
    }
}
