package com.siarheikuchuk.butil.core.services;

import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.SecureRandom;
import java.util.Arrays;
import javax.crypto.Cipher;
import javax.crypto.Mac;
import javax.crypto.spec.GCMParameterSpec;
import javax.crypto.spec.SecretKeySpec;

/**
 * AES-256 version 2: PBKDF2-HMAC-SHA512 with 210000 iterations and AES-GCM.
 * Each chunk is authenticated. The last chunk is marked so truncation is rejected.
 */
public final class EncryptionServiceV2 {
    static final int VERSION = 2;
    static final int CREATE_KEY_ITERATIONS = 210_000;
    private static final int KEY_SIZE_BITS = 256;
    private static final int CHUNK_SIZE = 1024 * 1024;
    private static final int SALT_SIZE = 32;
    private static final int NONCE_PREFIX_SIZE = 8;
    private static final int NONCE_SIZE = 12;
    private static final int TAG_SIZE = 16;
    private static final String HASH_ALGORITHM = "SHA512";
    private static final int MAX_HASH_ALGORITHM_LENGTH = 16;

    private EncryptionServiceV2() {
    }

    public static void encrypt(InputStream inputStream, OutputStream outputStream, String password) throws IOException {
        byte[] salt = new byte[SALT_SIZE];
        byte[] noncePrefix = new byte[NONCE_PREFIX_SIZE];
        SecureRandom random = new SecureRandom();
        random.nextBytes(salt);
        random.nextBytes(noncePrefix);

        byte[] header = buildHeader(salt, noncePrefix);
        outputStream.write(header);
        byte[] key = createKey(password, salt);

        byte[] chunk = new byte[CHUNK_SIZE];
        int pending = -1;
        int chunkIndex = 0;
        while (true) {
            int filled = fillChunk(inputStream, chunk, pending);
            pending = -1;
            boolean isLast;
            if (filled < CHUNK_SIZE) {
                isLast = true;
            } else {
                pending = inputStream.read();
                isLast = pending < 0;
            }
            encryptChunk(outputStream, key, header, noncePrefix, chunkIndex, isLast, chunk, filled);
            chunkIndex++;
            if (isLast) {
                break;
            }
        }
    }

    public static void decrypt(InputStream inputStream, OutputStream outputStream, String password) throws IOException {
        int version = readInt32Le(inputStream);
        if (version != VERSION) {
            throw new IllegalStateException("Unsupported version");
        }

        int keySizeBits = readInt32Le(inputStream);
        int iterations = readInt32Le(inputStream);
        int chunkSize = readInt32Le(inputStream);
        String hashAlgorithm = readAsciiString(inputStream);
        if (keySizeBits != KEY_SIZE_BITS || iterations != CREATE_KEY_ITERATIONS || chunkSize != CHUNK_SIZE) {
            throw new IllegalArgumentException("Unsupported encrypted file header");
        }
        if (!HASH_ALGORITHM.equals(hashAlgorithm)) {
            throw new IllegalArgumentException("hashAlgorithm");
        }

        byte[] salt = readExactly(inputStream, SALT_SIZE);
        byte[] noncePrefix = readExactly(inputStream, NONCE_PREFIX_SIZE);
        byte[] header = buildHeader(salt, noncePrefix);
        byte[] key = createKey(password, salt);

        int chunkIndex = 0;
        while (true) {
            int isLastByte = inputStream.read();
            if (isLastByte < 0) {
                throw new EOFException();
            }
            if (isLastByte != 0 && isLastByte != 1) {
                throw new IllegalArgumentException("Unsupported encrypted file header");
            }
            boolean isLast = isLastByte == 1;
            int plainLength = readInt32Le(inputStream);
            if (plainLength < 0 || plainLength > CHUNK_SIZE) {
                throw new IllegalArgumentException("Unsupported encrypted file header");
            }
            if (!isLast && plainLength != CHUNK_SIZE) {
                throw new IllegalArgumentException("Unsupported encrypted file header");
            }

            byte[] ciphertext = readExactly(inputStream, plainLength);
            byte[] tag = readExactly(inputStream, TAG_SIZE);
            byte[] plaintext = decryptChunk(key, header, noncePrefix, chunkIndex, isLast, ciphertext, tag);
            outputStream.write(plaintext);

            chunkIndex++;
            if (isLast) {
                if (inputStream.read() >= 0) {
                    throw new IllegalArgumentException("Unsupported encrypted file header");
                }
                break;
            }
        }
    }

    private static void encryptChunk(
            OutputStream outputStream,
            byte[] key,
            byte[] header,
            byte[] noncePrefix,
            int chunkIndex,
            boolean isLast,
            byte[] plaintext,
            int plainLength) throws IOException {
        try {
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(
                    Cipher.ENCRYPT_MODE,
                    new SecretKeySpec(key, "AES"),
                    new GCMParameterSpec(TAG_SIZE * 8, nonce(noncePrefix, chunkIndex)));
            cipher.updateAAD(aad(header, chunkIndex, isLast, plainLength));
            byte[] sealed = cipher.doFinal(plaintext, 0, plainLength);
            if (sealed.length != plainLength + TAG_SIZE) {
                throw new IllegalStateException("AES-GCM output length");
            }
            outputStream.write(isLast ? 1 : 0);
            writeInt32Le(outputStream, plainLength);
            outputStream.write(sealed, 0, plainLength);
            outputStream.write(sealed, plainLength, TAG_SIZE);
        } catch (GeneralSecurityException ex) {
            throw new IOException(ex.getMessage(), ex);
        }
    }

    private static byte[] decryptChunk(
            byte[] key,
            byte[] header,
            byte[] noncePrefix,
            int chunkIndex,
            boolean isLast,
            byte[] ciphertext,
            byte[] tag) throws IOException {
        try {
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(
                    Cipher.DECRYPT_MODE,
                    new SecretKeySpec(key, "AES"),
                    new GCMParameterSpec(TAG_SIZE * 8, nonce(noncePrefix, chunkIndex)));
            cipher.updateAAD(aad(header, chunkIndex, isLast, ciphertext.length));
            byte[] sealed = new byte[ciphertext.length + tag.length];
            System.arraycopy(ciphertext, 0, sealed, 0, ciphertext.length);
            System.arraycopy(tag, 0, sealed, ciphertext.length, tag.length);
            return cipher.doFinal(sealed);
        } catch (GeneralSecurityException ex) {
            throw new InvalidPasswordException(ex);
        }
    }

    private static byte[] buildHeader(byte[] salt, byte[] noncePrefix) throws IOException {
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        writeInt32Le(output, VERSION);
        writeInt32Le(output, KEY_SIZE_BITS);
        writeInt32Le(output, CREATE_KEY_ITERATIONS);
        writeInt32Le(output, CHUNK_SIZE);
        writeAsciiString(output, HASH_ALGORITHM);
        output.write(salt);
        output.write(noncePrefix);
        return output.toByteArray();
    }

    private static byte[] nonce(byte[] noncePrefix, int chunkIndex) {
        byte[] nonce = new byte[NONCE_SIZE];
        System.arraycopy(noncePrefix, 0, nonce, 0, NONCE_PREFIX_SIZE);
        nonce[8] = (byte) (chunkIndex >>> 24);
        nonce[9] = (byte) (chunkIndex >>> 16);
        nonce[10] = (byte) (chunkIndex >>> 8);
        nonce[11] = (byte) chunkIndex;
        return nonce;
    }

    private static byte[] aad(byte[] header, int chunkIndex, boolean isLast, int plainLength) {
        byte[] aad = Arrays.copyOf(header, header.length + 9);
        int offset = header.length;
        aad[offset] = (byte) chunkIndex;
        aad[offset + 1] = (byte) (chunkIndex >>> 8);
        aad[offset + 2] = (byte) (chunkIndex >>> 16);
        aad[offset + 3] = (byte) (chunkIndex >>> 24);
        aad[offset + 4] = isLast ? (byte) 1 : (byte) 0;
        aad[offset + 5] = (byte) plainLength;
        aad[offset + 6] = (byte) (plainLength >>> 8);
        aad[offset + 7] = (byte) (plainLength >>> 16);
        aad[offset + 8] = (byte) (plainLength >>> 24);
        return aad;
    }

    private static int fillChunk(InputStream inputStream, byte[] chunk, int pending) throws IOException {
        int filled = 0;
        if (pending >= 0) {
            chunk[0] = (byte) pending;
            filled = 1;
        }
        while (filled < chunk.length) {
            int read = inputStream.read(chunk, filled, chunk.length - filled);
            if (read < 0) {
                break;
            }
            filled += read;
        }
        return filled;
    }

    /** PBKDF2-HMAC-SHA512, UTF-8 password, output length equal to the salt. */
    static byte[] createKey(String password, byte[] salt) {
        byte[] passwordBytes = password.getBytes(StandardCharsets.UTF_8);
        try {
            Mac mac = Mac.getInstance("HmacSHA512");
            mac.init(new SecretKeySpec(passwordBytes, "HmacSHA512"));
            int hashLength = mac.getMacLength();
            int blocks = (salt.length + hashLength - 1) / hashLength;
            byte[] derived = new byte[salt.length];
            byte[] block = Arrays.copyOf(salt, salt.length + 4);
            int offset = 0;
            for (int index = 1; index <= blocks; index++) {
                block[salt.length] = (byte) (index >>> 24);
                block[salt.length + 1] = (byte) (index >>> 16);
                block[salt.length + 2] = (byte) (index >>> 8);
                block[salt.length + 3] = (byte) index;
                byte[] mixed = mac.doFinal(block);
                byte[] chunk = mixed.clone();
                for (int round = 1; round < CREATE_KEY_ITERATIONS; round++) {
                    mixed = mac.doFinal(mixed);
                    for (int i = 0; i < mixed.length; i++) {
                        chunk[i] ^= mixed[i];
                    }
                }
                int copy = Math.min(hashLength, derived.length - offset);
                System.arraycopy(chunk, 0, derived, offset, copy);
                offset += copy;
            }
            return derived;
        } catch (GeneralSecurityException ex) {
            throw new IllegalStateException(ex.getMessage(), ex);
        }
    }

    private static void writeInt32Le(OutputStream output, int value) throws IOException {
        output.write(value & 0xFF);
        output.write((value >>> 8) & 0xFF);
        output.write((value >>> 16) & 0xFF);
        output.write((value >>> 24) & 0xFF);
    }

    private static void writeAsciiString(OutputStream output, String value) throws IOException {
        byte[] bytes = value.getBytes(StandardCharsets.US_ASCII);
        write7BitEncodedInt(output, bytes.length);
        output.write(bytes);
    }

    private static void write7BitEncodedInt(OutputStream output, int value) throws IOException {
        int remaining = value;
        while (remaining > 0x7F) {
            output.write((remaining & 0x7F) | 0x80);
            remaining >>>= 7;
        }
        output.write(remaining);
    }

    private static int readInt32Le(InputStream input) throws IOException {
        int b0 = readByte(input);
        int b1 = readByte(input);
        int b2 = readByte(input);
        int b3 = readByte(input);
        return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
    }

    private static String readAsciiString(InputStream input) throws IOException {
        int length = read7BitEncodedInt(input);
        if (length < 0 || length > MAX_HASH_ALGORITHM_LENGTH) {
            throw new IllegalArgumentException("hashAlgorithm");
        }
        return new String(readExactly(input, length), StandardCharsets.US_ASCII);
    }

    private static int read7BitEncodedInt(InputStream input) throws IOException {
        int result = 0;
        int shift = 0;
        while (shift <= 28) {
            int current = readByte(input);
            result |= (current & 0x7F) << shift;
            if ((current & 0x80) == 0) {
                return result;
            }
            shift += 7;
        }
        throw new IOException("Invalid 7-bit encoded integer");
    }

    private static byte[] readExactly(InputStream input, int length) throws IOException {
        byte[] buffer = new byte[length];
        int offset = 0;
        while (offset < length) {
            int read = input.read(buffer, offset, length - offset);
            if (read < 0) {
                throw new EOFException();
            }
            offset += read;
        }
        return buffer;
    }

    private static int readByte(InputStream input) throws IOException {
        int value = input.read();
        if (value < 0) {
            throw new EOFException();
        }
        return value;
    }
}
