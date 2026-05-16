import base64
from Crypto.Cipher import AES
from Crypto.Util.Padding import unpad
import binascii


def decrypt_physics_lab_save(input_file, output_file):
    # 游戏硬编码的 Hex 密码串
    hex_password = "00086F1D53EFBD8F"

    # 真实实现不是“直接把字符串当 UTF-8 密钥”，而是按十六进制两两转字节。
    # CacheManager / AESEncryption 构造链里是 Password -> Key，Password + Password -> IV。
    key_bytes = binascii.unhexlify(hex_password)
    iv_bytes = binascii.unhexlify(hex_password * 2)

    # 这里会暴露出一个关键事实：原始 key 只有 8 字节，属于 RijndaelManaged 的
    # 非标准 key 长度；PyCryptodome 的 AES 不能直接用这种 key。
    if len(key_bytes) not in (16, 24, 32):
        raise ValueError(
            f"原始 key 长度为 {len(key_bytes)} 字节，已确认不是标准 AES-128/192/256 密钥；"
            "需要 RijndaelManaged 兼容实现才能继续解密。"
        )

    try:
        with open(input_file, "r", encoding="utf-8") as f:
            base64_content = f.read().strip()

        encrypted_data = base64.b64decode(base64_content)

        # 初始化 AES 解密器
        cipher = AES.new(key_bytes, AES.MODE_CBC, iv_bytes)

        # 解密并移除填充
        decrypted_data = unpad(cipher.decrypt(encrypted_data), AES.block_size)
        with open(output_file, "wb") as f:
            f.write(decrypted_data)
        print(f"成功解密到: {output_file}")
    except Exception as e:
        print(f"解密失败: {e}")


# 使用示例
decrypt_physics_lab_save("Preference.encyrpted", "Preference.json")
