package com.siarheikuchuk.butil.core.services;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;
import java.nio.file.AtomicMoveNotSupportedException;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import java.util.Base64;

/**
 * Encrypts with AES-256 version 2. Decrypts version 1 and version 2.
 */
public final class EncryptionService implements IEncryptionService {
    @Override
    public byte[] encryptAes256(byte[] data, String password) throws IOException {
        ByteArrayInputStream input = new ByteArrayInputStream(data);
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        encryptAes256(input, output, password);
        return output.toByteArray();
    }

    @Override
    public String encryptTextAes256Base64(String text, String password) throws IOException {
        byte[] plain = text.getBytes(StandardCharsets.UTF_8);
        return Base64.getEncoder().encodeToString(encryptAes256(plain, password));
    }

    @Override
    public void encryptAes256File(String inputFile, String outputFile, String password) throws IOException {
        try (InputStream input = new FileInputStream(inputFile);
                OutputStream output = new FileOutputStream(outputFile)) {
            encryptAes256(input, output, password);
        }
    }

    @Override
    public void encryptAes256(InputStream inputStream, OutputStream outputStream, String password) throws IOException {
        EncryptionServiceV2.encrypt(inputStream, outputStream, password);
    }

    @Override
    public String decryptTextAes256Base64(String text, String password) throws IOException {
        byte[] encrypted = Base64.getDecoder().decode(text);
        return new String(decryptAes256(encrypted, password), StandardCharsets.UTF_8);
    }

    @Override
    public byte[] decryptAes256(byte[] data, String password) throws IOException {
        ByteArrayInputStream input = new ByteArrayInputStream(data);
        ByteArrayOutputStream output = new ByteArrayOutputStream();
        decryptAes256(input, output, password);
        return output.toByteArray();
    }

    @Override
    public void decryptAes256(InputStream inputStream, OutputStream outputStream, String password) throws IOException {
        try {
            byte[] versionBytes = new byte[4];
            int offset = 0;
            while (offset < versionBytes.length) {
                int read = inputStream.read(versionBytes, offset, versionBytes.length - offset);
                if (read < 0) {
                    throw new IOException("Encrypted file is truncated.");
                }
                offset += read;
            }
            int version = (versionBytes[0] & 0xFF)
                    | ((versionBytes[1] & 0xFF) << 8)
                    | ((versionBytes[2] & 0xFF) << 16)
                    | ((versionBytes[3] & 0xFF) << 24);
            InputStream replay = new PrefixInputStream(versionBytes, inputStream);
            if (version == EncryptionServiceV1.VERSION) {
                EncryptionServiceV1.decrypt(replay, outputStream, password);
            } else if (version == EncryptionServiceV2.VERSION) {
                EncryptionServiceV2.decrypt(replay, outputStream, password);
            } else {
                throw new IllegalStateException("Unsupported version");
            }
        } catch (InvalidPasswordException ex) {
            throw ex;
        } catch (IOException | RuntimeException ex) {
            throw new InvalidPasswordException(ex);
        }
    }

    @Override
    public void decryptAes256File(String inputFile, String outputFile, String password) throws IOException {
        File output = new File(outputFile).getAbsoluteFile();
        File parent = output.getParentFile();
        if (parent == null) {
            throw new IOException("The password is incorrect.");
        }

        File temp = File.createTempFile("butil-decrypt-", ".part", parent);
        boolean moved = false;
        try {
            try (InputStream input = new FileInputStream(inputFile);
                    OutputStream tempOut = new FileOutputStream(temp)) {
                decryptAes256(input, tempOut, password);
            }
            try {
                Files.move(
                        temp.toPath(),
                        output.toPath(),
                        StandardCopyOption.REPLACE_EXISTING,
                        StandardCopyOption.ATOMIC_MOVE);
            } catch (AtomicMoveNotSupportedException ex) {
                Files.move(temp.toPath(), output.toPath(), StandardCopyOption.REPLACE_EXISTING);
            }
            moved = true;
        } finally {
            if (!moved && temp.exists() && !temp.delete()) {
                temp.deleteOnExit();
            }
        }
    }

    private static final class PrefixInputStream extends InputStream {
        private final byte[] prefix;
        private final InputStream inner;
        private int prefixOffset;

        private PrefixInputStream(byte[] prefix, InputStream inner) {
            this.prefix = prefix;
            this.inner = inner;
        }

        @Override
        public int read() throws IOException {
            if (prefixOffset < prefix.length) {
                return prefix[prefixOffset++] & 0xFF;
            }
            return inner.read();
        }

        @Override
        public int read(byte[] buffer, int offset, int length) throws IOException {
            if (length == 0) {
                return 0;
            }
            int written = 0;
            while (written < length && prefixOffset < prefix.length) {
                buffer[offset + written] = prefix[prefixOffset++];
                written++;
            }
            if (written == length) {
                return written;
            }
            int read = inner.read(buffer, offset + written, length - written);
            if (read < 0) {
                return written == 0 ? -1 : written;
            }
            return written + read;
        }
    }
}
