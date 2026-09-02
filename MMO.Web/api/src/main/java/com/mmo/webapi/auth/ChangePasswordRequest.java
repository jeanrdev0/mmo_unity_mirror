package com.mmo.webapi.auth;

import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.Size;

public record ChangePasswordRequest(
    @NotBlank(message = "Current password is required.")
    @Size(max = 64, message = "Current password is too long.")
    String currentPassword,

    @NotBlank(message = "New password is required.")
    @Size(min = 8, max = 64, message = "Use 8 to 64 characters.")
    String newPassword,

    @NotBlank(message = "Password confirmation is required.")
    @Size(max = 64, message = "Password confirmation is too long.")
    String passwordConfirmation) {
}
