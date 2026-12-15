namespace AwithGameFrame.Core
{
    /// <summary>
    /// 游戏常量定义
    /// </summary>
    public static class GameConstants
    {
        #region UI相关常量
        /// <summary>开始按钮名称常量。</summary>
        public const string UI_BUTTON_START = "ButtonStart";
        /// <summary>退出按钮名称常量。</summary>
        public const string UI_BUTTON_QUIT = "ButtonQuit";
        /// <summary>测试面板名称常量。</summary>
        public const string UI_PANEL_TEST = "testpanel";
        #endregion

        #region 资源路径常量
        /// <summary>测试立方体资源路径。</summary>
        public const string TEST_CUBE_PATH = "Test/Cube";
        /// <summary>测试球体资源路径。</summary>
        public const string TEST_SPHERE_PATH = "Test/Sphere";
        /// <summary>UI 画布资源路径。</summary>
        public const string UI_CANVAS_PATH = "UI/Canvas";
        /// <summary>UI 事件系统资源路径。</summary>
        public const string UI_EVENTSYSTEM_PATH = "UI/EventSystem";
        #endregion

        #region 音频路径常量
        /// <summary>背景音乐资源路径前缀。</summary>
        public const string MUSIC_BGM_PATH = "Music/BGM/";
        /// <summary>音效资源路径前缀。</summary>
        public const string MUSIC_SFX_PATH = "Music/SFX/";
        /// <summary>语音资源路径前缀。</summary>
        public const string MUSIC_VOICE_PATH = "Music/Voice/";
        #endregion

        #region 游戏配置常量
        /// <summary>默认 UI 缩放比例。</summary>
        public const float DEFAULT_UI_SCALE = 2.0f;
        /// <summary>默认面板延迟时间（秒）。</summary>
        public const int DEFAULT_PANEL_DELAY = 3;
        #endregion
    }
}
