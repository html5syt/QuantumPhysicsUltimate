using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace DecryptTools;

internal static class Program
{
    private const string DefaultPasswordHex = "00086F1D53EFBD8F";
    private const int BlockSizeBytes = 16;

    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintHelp();
            return 1;
        }

        int argIndex = 0;
        while (argIndex < args.Length && args[argIndex] == "--")
        {
            argIndex++;
        }

        if (argIndex >= args.Length)
        {
            PrintHelp();
            return 1;
        }

        if (IsHelp(args[argIndex]))
        {
            PrintHelp();
            return 0;
        }

        string mode = args[argIndex].Trim().ToLowerInvariant();
        var positional = new List<string>();
        var options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (int i = argIndex + 1; i < args.Length; i++)
        {
            string arg = args[i];

            if (IsHelp(arg))
            {
                PrintHelp();
                return 0;
            }

            if (!arg.StartsWith("-", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            string key;
            string value;
            int equalsIndex = arg.IndexOf("=");
            if (equalsIndex > 1)
            {
                key = NormalizeOptionName(arg[..equalsIndex]);
                value = arg[(equalsIndex + 1)..];
            }
            else
            {
                key = NormalizeOptionName(arg);
                if (i + 1 >= args.Length || args[i + 1].StartsWith("-", StringComparison.Ordinal))
                {
                    throw new ArgumentException($"缺少选项 {arg} 的值。");
                }

                value = args[++i];
            }

            options[key] = value;
        }

        try
        {
            string inputPath = ResolveValue(options, positional, 0, "input", "i");
            string outputPath = ResolveValue(options, positional, 1, "output", "o");
            string passwordHex = ResolveValue(options, positional, 2, DefaultPasswordHex, "password-hex", "password", "key-hex", "key", "p");

            byte[] keyBytes = HexToBytes(passwordHex);
            byte[] ivBytes = HexToBytes(passwordHex + passwordHex);

            if (mode == "decrypt" || mode == "dec" || mode == "d")
            {
                DecryptFile(inputPath, outputPath, keyBytes, ivBytes);
                return 0;
            }

            if (mode == "encrypt" || mode == "enc" || mode == "e")
            {
                EncryptFile(inputPath, outputPath, keyBytes, ivBytes);
                return 0;
            }

            Console.Error.WriteLine($"未知模式：{mode}");
            PrintHelp();
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"失败：{ex.Message}");
            return 2;
        }
    }

    private static void DecryptFile(string inputPath, string outputPath, byte[] keyBytes, byte[] ivBytes)
    {
        if (keyBytes.Length % 4 != 0)
        {
            throw new ArgumentException($"密钥长度必须是 4 字节倍数，当前为 {keyBytes.Length} 字节。");
        }

        byte[] encryptedBytes = Convert.FromBase64String(File.ReadAllText(inputPath, Encoding.UTF8));
        byte[] plaintext = RijndaelCbc.Transform(encryptedBytes, keyBytes, ivBytes, decrypt: true);
        plaintext = Pkcs7.RemovePadding(plaintext, BlockSizeBytes);

        File.WriteAllBytes(outputPath, plaintext);
        Console.WriteLine($"已解密：{outputPath}");
    }

    private static void EncryptFile(string inputPath, string outputPath, byte[] keyBytes, byte[] ivBytes)
    {
        if (keyBytes.Length % 4 != 0)
        {
            throw new ArgumentException($"密钥长度必须是 4 字节倍数，当前为 {keyBytes.Length} 字节。");
        }

        byte[] plaintext = File.ReadAllBytes(inputPath);
        byte[] padded = Pkcs7.AddPadding(plaintext, BlockSizeBytes);
        byte[] ciphertext = RijndaelCbc.Transform(padded, keyBytes, ivBytes, decrypt: false);
        string base64 = Convert.ToBase64String(ciphertext);

        File.WriteAllText(outputPath, base64, new UTF8Encoding(false));
        Console.WriteLine($"已加密：{outputPath}");
    }

    private static string ResolveValue(
        IReadOnlyDictionary<string, string> options,
        IReadOnlyList<string> positional,
        int positionalIndex,
        params string[] optionNames)
    {
        return ResolveValue(options, positional, positionalIndex, null, optionNames);
    }

    private static string ResolveValue(
        IReadOnlyDictionary<string, string> options,
        IReadOnlyList<string> positional,
        int positionalIndex,
        string? defaultValue,
        params string[] optionNames)
    {
        foreach (string optionName in optionNames)
        {
            if (options.TryGetValue(NormalizeOptionName(optionName), out string? value) && !string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        if (positionalIndex < positional.Count && !string.IsNullOrWhiteSpace(positional[positionalIndex]))
        {
            return positional[positionalIndex];
        }

        if (!string.IsNullOrWhiteSpace(defaultValue))
        {
            return defaultValue;
        }

        string primaryName = optionNames.Length > 0 ? optionNames[0] : $"arg{positionalIndex + 1}";
        throw new ArgumentException($"缺少参数：{primaryName}");
    }

    private static string NormalizeOptionName(string name)
    {
        return name.Trim().TrimStart('-').ToLowerInvariant();
    }

    private static bool IsHelp(string arg)
    {
        return arg is "-h" or "--help" or "/?";
    }

    private static void PrintHelp()
    {
        Console.WriteLine("QuantumPhysics 存档加解密工具");
        Console.WriteLine();
        Console.WriteLine("用法：");
        Console.WriteLine("  dotnet run --project decrypt-tools -- decrypt <input> <output> [passwordHex]");
        Console.WriteLine("  dotnet run --project decrypt-tools -- encrypt <input> <output> [passwordHex]");
        Console.WriteLine();
        Console.WriteLine("也支持选项形式：");
        Console.WriteLine("  dotnet run --project decrypt-tools -- decrypt --input <input> --output <output> --password-hex <passwordHex>");
        Console.WriteLine();
        Console.WriteLine($"默认密码串：{DefaultPasswordHex}");
        Console.WriteLine("说明：程序会先将密码串按十六进制转字节，再使用 Rijndael 128-bit CBC + PKCS7 和 Base64 包装进行处理。");
    }

    private static byte[] HexToBytes(string hex)
    {
        string normalized = hex.Trim();
        if ((normalized.Length & 1) != 0)
        {
            throw new ArgumentException("十六进制字符串长度必须为偶数。");
        }

        try
        {
            return Convert.FromHexString(normalized);
        }
        catch (FormatException ex)
        {
            throw new ArgumentException("包含非法的十六进制字符。", ex);
        }
    }
}

internal static class Pkcs7
{
    public static byte[] AddPadding(byte[] input, int blockSizeBytes)
    {
        int paddingSize = blockSizeBytes - (input.Length % blockSizeBytes);
        if (paddingSize == 0)
        {
            paddingSize = blockSizeBytes;
        }

        byte[] output = new byte[input.Length + paddingSize];
        Buffer.BlockCopy(input, 0, output, 0, input.Length);
        for (int i = input.Length; i < output.Length; i++)
        {
            output[i] = (byte)paddingSize;
        }

        return output;
    }

    public static byte[] RemovePadding(byte[] input, int blockSizeBytes)
    {
        if (input.Length == 0 || (input.Length % blockSizeBytes) != 0)
        {
            throw new CryptographicException("密文长度不是合法的块大小倍数。");
        }

        int paddingSize = input[^1];
        if (paddingSize < 1 || paddingSize > blockSizeBytes)
        {
            throw new CryptographicException("Padding is incorrect.");
        }

        int start = input.Length - paddingSize;
        for (int i = start; i < input.Length; i++)
        {
            if (input[i] != (byte)paddingSize)
            {
                throw new CryptographicException("Padding is incorrect.");
            }
        }

        byte[] output = new byte[start];
        Buffer.BlockCopy(input, 0, output, 0, start);
        return output;
    }
}

internal static class RijndaelCbc
{
    public static byte[] Transform(byte[] input, byte[] keyBytes, byte[] ivBytes, bool decrypt)
    {
        if (ivBytes.Length != 16)
        {
            throw new ArgumentException("CBC 模式的 IV 必须是 16 字节。");
        }

        if ((input.Length % 16) != 0)
        {
            throw new CryptographicException("输入长度不是 16 字节的倍数。");
        }

        var cipher = new Rijndael128Cipher(keyBytes);
        byte[] output = new byte[input.Length];
        byte[] previous = new byte[16];
        Buffer.BlockCopy(ivBytes, 0, previous, 0, 16);

        byte[] block = new byte[16];
        byte[] transformed = new byte[16];

        for (int offset = 0; offset < input.Length; offset += 16)
        {
            Buffer.BlockCopy(input, offset, block, 0, 16);

            if (!decrypt)
            {
                for (int i = 0; i < 16; i++)
                {
                    block[i] ^= previous[i];
                }

                cipher.EncryptBlock(block, transformed);
                Buffer.BlockCopy(transformed, 0, output, offset, 16);
                Buffer.BlockCopy(transformed, 0, previous, 0, 16);
            }
            else
            {
                cipher.DecryptBlock(block, transformed);
                for (int i = 0; i < 16; i++)
                {
                    transformed[i] ^= previous[i];
                }

                Buffer.BlockCopy(transformed, 0, output, offset, 16);
                Buffer.BlockCopy(block, 0, previous, 0, 16);
            }
        }

        return output;
    }
}

internal sealed class Rijndael128Cipher
{
    private static readonly byte[] SBox =
    [
        0x63, 0x7C, 0x77, 0x7B, 0xF2, 0x6B, 0x6F, 0xC5, 0x30, 0x01, 0x67, 0x2B, 0xFE, 0xD7, 0xAB, 0x76,
        0xCA, 0x82, 0xC9, 0x7D, 0xFA, 0x59, 0x47, 0xF0, 0xAD, 0xD4, 0xA2, 0xAF, 0x9C, 0xA4, 0x72, 0xC0,
        0xB7, 0xFD, 0x93, 0x26, 0x36, 0x3F, 0xF7, 0xCC, 0x34, 0xA5, 0xE5, 0xF1, 0x71, 0xD8, 0x31, 0x15,
        0x04, 0xC7, 0x23, 0xC3, 0x18, 0x96, 0x05, 0x9A, 0x07, 0x12, 0x80, 0xE2, 0xEB, 0x27, 0xB2, 0x75,
        0x09, 0x83, 0x2C, 0x1A, 0x1B, 0x6E, 0x5A, 0xA0, 0x52, 0x3B, 0xD6, 0xB3, 0x29, 0xE3, 0x2F, 0x84,
        0x53, 0xD1, 0x00, 0xED, 0x20, 0xFC, 0xB1, 0x5B, 0x6A, 0xCB, 0xBE, 0x39, 0x4A, 0x4C, 0x58, 0xCF,
        0xD0, 0xEF, 0xAA, 0xFB, 0x43, 0x4D, 0x33, 0x85, 0x45, 0xF9, 0x02, 0x7F, 0x50, 0x3C, 0x9F, 0xA8,
        0x51, 0xA3, 0x40, 0x8F, 0x92, 0x9D, 0x38, 0xF5, 0xBC, 0xB6, 0xDA, 0x21, 0x10, 0xFF, 0xF3, 0xD2,
        0xCD, 0x0C, 0x13, 0xEC, 0x5F, 0x97, 0x44, 0x17, 0xC4, 0xA7, 0x7E, 0x3D, 0x64, 0x5D, 0x19, 0x73,
        0x60, 0x81, 0x4F, 0xDC, 0x22, 0x2A, 0x90, 0x88, 0x46, 0xEE, 0xB8, 0x14, 0xDE, 0x5E, 0x0B, 0xDB,
        0xE0, 0x32, 0x3A, 0x0A, 0x49, 0x06, 0x24, 0x5C, 0xC2, 0xD3, 0xAC, 0x62, 0x91, 0x95, 0xE4, 0x79,
        0xE7, 0xC8, 0x37, 0x6D, 0x8D, 0xD5, 0x4E, 0xA9, 0x6C, 0x56, 0xF4, 0xEA, 0x65, 0x7A, 0xAE, 0x08,
        0xBA, 0x78, 0x25, 0x2E, 0x1C, 0xA6, 0xB4, 0xC6, 0xE8, 0xDD, 0x74, 0x1F, 0x4B, 0xBD, 0x8B, 0x8A,
        0x70, 0x3E, 0xB5, 0x66, 0x48, 0x03, 0xF6, 0x0E, 0x61, 0x35, 0x57, 0xB9, 0x86, 0xC1, 0x1D, 0x9E,
        0xE1, 0xF8, 0x98, 0x11, 0x69, 0xD9, 0x8E, 0x94, 0x9B, 0x1E, 0x87, 0xE9, 0xCE, 0x55, 0x28, 0xDF,
        0x8C, 0xA1, 0x89, 0x0D, 0xBF, 0xE6, 0x42, 0x68, 0x41, 0x99, 0x2D, 0x0F, 0xB0, 0x54, 0xBB, 0x16
    ];

    private static readonly byte[] InvSBox =
    [
        0x52, 0x09, 0x6A, 0xD5, 0x30, 0x36, 0xA5, 0x38, 0xBF, 0x40, 0xA3, 0x9E, 0x81, 0xF3, 0xD7, 0xFB,
        0x7C, 0xE3, 0x39, 0x82, 0x9B, 0x2F, 0xFF, 0x87, 0x34, 0x8E, 0x43, 0x44, 0xC4, 0xDE, 0xE9, 0xCB,
        0x54, 0x7B, 0x94, 0x32, 0xA6, 0xC2, 0x23, 0x3D, 0xEE, 0x4C, 0x95, 0x0B, 0x42, 0xFA, 0xC3, 0x4E,
        0x08, 0x2E, 0xA1, 0x66, 0x28, 0xD9, 0x24, 0xB2, 0x76, 0x5B, 0xA2, 0x49, 0x6D, 0x8B, 0xD1, 0x25,
        0x72, 0xF8, 0xF6, 0x64, 0x86, 0x68, 0x98, 0x16, 0xD4, 0xA4, 0x5C, 0xCC, 0x5D, 0x65, 0xB6, 0x92,
        0x6C, 0x70, 0x48, 0x50, 0xFD, 0xED, 0xB9, 0xDA, 0x5E, 0x15, 0x46, 0x57, 0xA7, 0x8D, 0x9D, 0x84,
        0x90, 0xD8, 0xAB, 0x00, 0x8C, 0xBC, 0xD3, 0x0A, 0xF7, 0xE4, 0x58, 0x05, 0xB8, 0xB3, 0x45, 0x06,
        0xD0, 0x2C, 0x1E, 0x8F, 0xCA, 0x3F, 0x0F, 0x02, 0xC1, 0xAF, 0xBD, 0x03, 0x01, 0x13, 0x8A, 0x6B,
        0x3A, 0x91, 0x11, 0x41, 0x4F, 0x67, 0xDC, 0xEA, 0x97, 0xF2, 0xCF, 0xCE, 0xF0, 0xB4, 0xE6, 0x73,
        0x96, 0xAC, 0x74, 0x22, 0xE7, 0xAD, 0x35, 0x85, 0xE2, 0xF9, 0x37, 0xE8, 0x1C, 0x75, 0xDF, 0x6E,
        0x47, 0xF1, 0x1A, 0x71, 0x1D, 0x29, 0xC5, 0x89, 0x6F, 0xB7, 0x62, 0x0E, 0xAA, 0x18, 0xBE, 0x1B,
        0xFC, 0x56, 0x3E, 0x4B, 0xC6, 0xD2, 0x79, 0x20, 0x9A, 0xDB, 0xC0, 0xFE, 0x78, 0xCD, 0x5A, 0xF4,
        0x1F, 0xDD, 0xA8, 0x33, 0x88, 0x07, 0xC7, 0x31, 0xB1, 0x12, 0x10, 0x59, 0x27, 0x80, 0xEC, 0x5F,
        0x60, 0x51, 0x7F, 0xA9, 0x19, 0xB5, 0x4A, 0x0D, 0x2D, 0xE5, 0x7A, 0x9F, 0x93, 0xC9, 0x9C, 0xEF,
        0xA0, 0xE0, 0x3B, 0x4D, 0xAE, 0x2A, 0xF5, 0xB0, 0xC8, 0xEB, 0xBB, 0x3C, 0x83, 0x53, 0x99, 0x61,
        0x17, 0x2B, 0x04, 0x7E, 0xBA, 0x77, 0xD6, 0x26, 0xE1, 0x69, 0x14, 0x63, 0x55, 0x21, 0x0C, 0x7D
    ];

    private readonly uint[] roundKeys;
    private readonly int rounds;

    public Rijndael128Cipher(byte[] keyBytes)
    {
        if (keyBytes.Length == 0 || (keyBytes.Length % 4) != 0)
        {
            throw new ArgumentException("Rijndael 密钥长度必须为 4 字节倍数。");
        }

        int nk = keyBytes.Length / 4;
        int nb = 4;
        rounds = Math.Max(nb, nk) + 6;
        roundKeys = ExpandKey(keyBytes, nk, nb, rounds);
    }

    public void EncryptBlock(ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<byte> state = stackalloc byte[16];
        input[..16].CopyTo(state);

        AddRoundKey(state, 0);

        for (int round = 1; round < rounds; round++)
        {
            SubBytes(state);
            ShiftRows(state);
            MixColumns(state);
            AddRoundKey(state, round);
        }

        SubBytes(state);
        ShiftRows(state);
        AddRoundKey(state, rounds);

        state.CopyTo(output);
    }

    public void DecryptBlock(ReadOnlySpan<byte> input, Span<byte> output)
    {
        Span<byte> state = stackalloc byte[16];
        input[..16].CopyTo(state);

        AddRoundKey(state, rounds);

        for (int round = rounds - 1; round > 0; round--)
        {
            InvShiftRows(state);
            InvSubBytes(state);
            AddRoundKey(state, round);
            InvMixColumns(state);
        }

        InvShiftRows(state);
        InvSubBytes(state);
        AddRoundKey(state, 0);

        state.CopyTo(output);
    }

    private static uint[] ExpandKey(byte[] keyBytes, int nk, int nb, int rounds)
    {
        uint[] w = new uint[nb * (rounds + 1)];

        for (int i = 0; i < nk; i++)
        {
            w[i] = ReadUInt32BigEndian(keyBytes, i * 4);
        }

        for (int i = nk; i < w.Length; i++)
        {
            uint temp = w[i - 1];
            if (i % nk == 0)
            {
                temp = SubWord(RotWord(temp)) ^ GetRcon((i / nk) - 1);
            }
            else if (nk > 6 && (i % nk) == 4)
            {
                temp = SubWord(temp);
            }

            w[i] = w[i - nk] ^ temp;
        }

        return w;
    }

    private static uint GetRcon(int index)
    {
        if (index < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(index));
        }

        uint value = 0x01000000u;
        for (int i = 0; i < index; i++)
        {
            value = (value & 0x80000000u) != 0 ? (value << 1) ^ 0x1B000000u : value << 1;
        }

        return value;
    }

    private void AddRoundKey(Span<byte> state, int round)
    {
        int baseIndex = round * 4;
        for (int col = 0; col < 4; col++)
        {
            uint word = roundKeys[baseIndex + col];
            int offset = col * 4;
            state[offset] ^= (byte)(word >> 24);
            state[offset + 1] ^= (byte)(word >> 16);
            state[offset + 2] ^= (byte)(word >> 8);
            state[offset + 3] ^= (byte)word;
        }
    }

    private static void SubBytes(Span<byte> state)
    {
        for (int i = 0; i < state.Length; i++)
        {
            state[i] = SBox[state[i]];
        }
    }

    private static void InvSubBytes(Span<byte> state)
    {
        for (int i = 0; i < state.Length; i++)
        {
            state[i] = InvSBox[state[i]];
        }
    }

    private static void ShiftRows(Span<byte> state)
    {
        Span<byte> temp = stackalloc byte[16];

        temp[0] = state[0];
        temp[4] = state[4];
        temp[8] = state[8];
        temp[12] = state[12];

        temp[1] = state[5];
        temp[5] = state[9];
        temp[9] = state[13];
        temp[13] = state[1];

        temp[2] = state[10];
        temp[6] = state[14];
        temp[10] = state[2];
        temp[14] = state[6];

        temp[3] = state[15];
        temp[7] = state[3];
        temp[11] = state[7];
        temp[15] = state[11];

        temp.CopyTo(state);
    }

    private static void InvShiftRows(Span<byte> state)
    {
        Span<byte> temp = stackalloc byte[16];

        temp[0] = state[0];
        temp[4] = state[4];
        temp[8] = state[8];
        temp[12] = state[12];

        temp[1] = state[13];
        temp[5] = state[1];
        temp[9] = state[5];
        temp[13] = state[9];

        temp[2] = state[10];
        temp[6] = state[14];
        temp[10] = state[2];
        temp[14] = state[6];

        temp[3] = state[7];
        temp[7] = state[11];
        temp[11] = state[15];
        temp[15] = state[3];

        temp.CopyTo(state);
    }

    private static void MixColumns(Span<byte> state)
    {
        for (int col = 0; col < 4; col++)
        {
            int offset = col * 4;
            byte s0 = state[offset];
            byte s1 = state[offset + 1];
            byte s2 = state[offset + 2];
            byte s3 = state[offset + 3];

            state[offset] = (byte)(GfMul(s0, 2) ^ GfMul(s1, 3) ^ s2 ^ s3);
            state[offset + 1] = (byte)(s0 ^ GfMul(s1, 2) ^ GfMul(s2, 3) ^ s3);
            state[offset + 2] = (byte)(s0 ^ s1 ^ GfMul(s2, 2) ^ GfMul(s3, 3));
            state[offset + 3] = (byte)(GfMul(s0, 3) ^ s1 ^ s2 ^ GfMul(s3, 2));
        }
    }

    private static void InvMixColumns(Span<byte> state)
    {
        for (int col = 0; col < 4; col++)
        {
            int offset = col * 4;
            byte s0 = state[offset];
            byte s1 = state[offset + 1];
            byte s2 = state[offset + 2];
            byte s3 = state[offset + 3];

            state[offset] = (byte)(GfMul(s0, 14) ^ GfMul(s1, 11) ^ GfMul(s2, 13) ^ GfMul(s3, 9));
            state[offset + 1] = (byte)(GfMul(s0, 9) ^ GfMul(s1, 14) ^ GfMul(s2, 11) ^ GfMul(s3, 13));
            state[offset + 2] = (byte)(GfMul(s0, 13) ^ GfMul(s1, 9) ^ GfMul(s2, 14) ^ GfMul(s3, 11));
            state[offset + 3] = (byte)(GfMul(s0, 11) ^ GfMul(s1, 13) ^ GfMul(s2, 9) ^ GfMul(s3, 14));
        }
    }

    private static byte GfMul(byte value, int multiplier)
    {
        byte result = 0;
        byte a = value;
        int b = multiplier;

        while (b != 0)
        {
            if ((b & 1) != 0)
            {
                result ^= a;
            }

            bool highBitSet = (a & 0x80) != 0;
            a <<= 1;
            if (highBitSet)
            {
                a ^= 0x1B;
            }

            b >>= 1;
        }

        return result;
    }

    private static uint RotWord(uint value)
    {
        return (value << 8) | (value >> 24);
    }

    private static uint SubWord(uint value)
    {
        return ((uint)SBox[(value >> 24) & 0xFF] << 24)
             | ((uint)SBox[(value >> 16) & 0xFF] << 16)
             | ((uint)SBox[(value >> 8) & 0xFF] << 8)
             | SBox[value & 0xFF];
    }

    private static uint ReadUInt32BigEndian(byte[] input, int offset)
    {
        return ((uint)input[offset] << 24)
             | ((uint)input[offset + 1] << 16)
             | ((uint)input[offset + 2] << 8)
             | input[offset + 3];
    }
}