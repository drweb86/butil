package com.siarheikuchuk.butil.core.tasks

object FileNameValidator {
    fun isValid(name: String): Boolean {
        if (name.isBlank()) return false
        if (name == "." || name.contains("..") || name.contains('/') || name.contains('\\')) return false

        var index = 0
        while (index < name.length) {
            val codePoint = name.codePointAt(index)
            if (!isAllowed(codePoint)) return false
            index += Character.charCount(codePoint)
        }
        return true
    }

    private fun isAllowed(codePoint: Int): Boolean {
        // Icon characters from help/Icons.md: emoji, ZWJ sequences, skin tones, and ‼ ⁉.
        if (codePoint == ' '.code || codePoint == '.'.code || codePoint == '_'.code ||
            codePoint == '-'.code || codePoint == '('.code || codePoint == ')'.code ||
            codePoint == 0x200D || codePoint == 0x203C || codePoint == 0x2049
        ) {
            return true
        }
        if (codePoint in 0x1F3FB..0x1F3FF) return true
        if (Character.isLetter(codePoint) || Character.isDigit(codePoint)) return true
        return when (Character.getType(codePoint)) {
            Character.NON_SPACING_MARK.toInt(),
            Character.COMBINING_SPACING_MARK.toInt(),
            Character.ENCLOSING_MARK.toInt(),
            Character.OTHER_SYMBOL.toInt(),
            -> true
            else -> false
        }
    }
}
