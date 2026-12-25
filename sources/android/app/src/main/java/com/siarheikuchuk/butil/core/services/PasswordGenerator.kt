package com.siarheikuchuk.butil.core.services

import java.security.SecureRandom

object PasswordGenerator {
    const val LENGTH = 255
    private const val ALPHABET = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789"

    fun generate(): String {
        val random = SecureRandom()
        return CharArray(LENGTH) { ALPHABET[random.nextInt(ALPHABET.length)] }.concatToString()
    }
}
