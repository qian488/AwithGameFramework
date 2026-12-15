using System;

namespace AwithGameFrame.Core.Config
{
    /// <summary>
    /// 游戏配置数据基类
    /// 所有游戏配置数据都应该继承此类
    /// </summary>
    [Serializable]
    public abstract class GameConfigData
    {
        /// <summary>
        /// 配置ID
        /// </summary>
        public int id;

        /// <summary>
        /// 配置名称
        /// </summary>
        public string name;

        /// <summary>
        /// 验证配置数据
        /// </summary>
        /// <returns>是否有效</returns>
        public virtual bool Validate()
        {
            return id > 0 && !string.IsNullOrEmpty(name);
        }
    }

    /// <summary>
    /// 角色配置数据示例
    /// </summary>
    [Serializable]
    public class CharacterConfig : GameConfigData
    {
        /// <summary>生命值。</summary>
        public float health;
        /// <summary>攻击力。</summary>
        public float attack;
        /// <summary>移动速度。</summary>
        public float speed;
        /// <summary>防御力。</summary>
        public float defense;

        /// <summary>验证角色配置数据是否有效。</summary>
        public override bool Validate()
        {
            return base.Validate() && health > 0 && attack >= 0 && speed > 0 && defense >= 0;
        }
    }

    /// <summary>
    /// 武器配置数据示例
    /// </summary>
    [Serializable]
    public class WeaponConfig : GameConfigData
    {
        /// <summary>武器伤害值。</summary>
        public int damage;
        /// <summary>武器攻击速度。</summary>
        public float attackSpeed;

        /// <summary>验证武器配置数据是否有效。</summary>
        public override bool Validate()
        {
            return base.Validate() && damage > 0 && attackSpeed > 0;
        }
    }
}
