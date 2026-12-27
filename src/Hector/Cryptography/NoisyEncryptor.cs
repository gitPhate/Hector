using System;
using System.Collections.Generic;
using System.Text;

namespace Hector.Cryptography
{
    /// <summary>
    /// Obfuscates a string: UTF-8 bytes, every bit inverted, the whole bit string reversed, each bit written as a random
    /// char of the "zero" or "one" alphabet, optionally followed by a random "noise" char.
    /// </summary>
    /// <remarks>
    /// This is obfuscation without a key, not encryption: anyone knowing the format can read the value.
    /// Do not use it to protect secrets.
    /// </remarks>
    public static class NoisyEncryptor
    {
        private const string CharsForZero = "/[]{~)@#_,;:";
        private const string CharsForOne = "+-%?}<>(!";
        private const string CharsForNoise = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789&|*^=";

        private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>Obfuscates <paramref name="value"/>.</summary>
        /// <param name="value">The text to obfuscate.</param>
        /// <param name="noisePercentage">Probability (0-100) of appending a noise char after each encoded bit.</param>
        /// <exception cref="ArgumentNullException">The value is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The noise percentage is outside 0-100.</exception>
        /// <exception cref="ArgumentException">The value is not valid UTF-16, such as a lone surrogate.</exception>
        public static string Encode(string value, int noisePercentage = 0)
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentOutOfRangeException.ThrowIfNegative(noisePercentage);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(noisePercentage, 100);

            byte[] bytes;
            try
            {
                bytes = StrictUtf8.GetBytes(value);
            }
            catch (EncoderFallbackException ex)
            {
                throw new ArgumentException("The value is not a valid UTF-16 string", nameof(value), ex);
            }

            StringBuilder buffer = new(bytes.Length * 8 * 2);

            // Inverting the bits and reversing the whole bit string means: last byte first, least significant bit first.
            for (int i = bytes.Length - 1; i >= 0; i--)
            {
                for (int bit = 0; bit < 8; bit++)
                {
                    bool invertedBit = ((bytes[i] >> bit) & 1) == 0;
                    buffer.Append(RandomChar(invertedBit ? CharsForOne : CharsForZero));

                    if (Random.Shared.Next(100) < noisePercentage)
                    {
                        buffer.Append(RandomChar(CharsForNoise));
                    }
                }
            }

            return buffer.ToString();
        }

        /// <summary>Reads back a value produced by <see cref="Encode"/>.</summary>
        /// <remarks>A value cut by whole bytes cannot be detected and decodes to a shorter text.</remarks>
        /// <param name="value">The obfuscated text.</param>
        /// <exception cref="ArgumentNullException">The value is null.</exception>
        /// <exception cref="ArgumentException">The value contains chars outside the alphabets, does not hold a whole number of bytes, or does not decode to valid UTF-8.</exception>
        public static string Decode(string value)
        {
            ArgumentNullException.ThrowIfNull(value);

            List<bool> bits = new(value.Length);

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (CharsForNoise.Contains(c, StringComparison.Ordinal))
                {
                    continue;
                }

                if (CharsForZero.Contains(c, StringComparison.Ordinal))
                {
                    bits.Add(false);
                }
                else if (CharsForOne.Contains(c, StringComparison.Ordinal))
                {
                    bits.Add(true);
                }
                else
                {
                    throw new ArgumentException($"Invalid character '{c}' at position {i}", nameof(value));
                }
            }

            if (bits.Count % 8 != 0)
            {
                throw new ArgumentException($"The value holds {bits.Count} bits, which is not a whole number of bytes", nameof(value));
            }

            bits.Reverse();

            byte[] bytes = new byte[bits.Count / 8];
            for (int i = 0; i < bytes.Length; i++)
            {
                int invertedByte = 0;
                for (int bit = 0; bit < 8; bit++)
                {
                    invertedByte = (invertedByte << 1) | (bits[(8 * i) + bit] ? 1 : 0);
                }

                bytes[i] = (byte)~invertedByte;
            }

            try
            {
                return StrictUtf8.GetString(bytes);
            }
            catch (DecoderFallbackException ex)
            {
                throw new ArgumentException("The value does not decode to a valid UTF-8 string", nameof(value), ex);
            }
        }

        private static char RandomChar(string alphabet) => alphabet[Random.Shared.Next(alphabet.Length)];
    }
}
