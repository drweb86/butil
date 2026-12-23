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
        if (codePoint == ' '.code || codePoint == '.'.code || codePoint == '_'.code ||
            codePoint == '-'.code || codePoint == '('.code || codePoint == ')'.code
        ) {
            return true
        }
        if (Character.isLetter(codePoint) || Character.isDigit(codePoint)) return true
        return when (Character.getType(codePoint)) {
            Character.NON_SPACING_MARK.toInt(),
            Character.COMBINING_SPACING_MARK.toInt(),
            Character.ENCLOSING_MARK.toInt(),
            -> true
            else -> false
        }
    }
}
