package com.mmo.webapi.auth;

import jakarta.validation.constraints.NotBlank;
import jakarta.validation.constraints.Pattern;
import jakarta.validation.constraints.Size;

public record RegisterRequest(
    @NotBlank(message = "Username is required.")
    @Pattern(regexp = "^[A-Za-z0-9]{3,32}$", message = "Use 3 to 32 letters or numbers.")
    String username,

    @NotBlank(message = "Password is required.")
    @Size(min = 8, max = 64, message = "Use 8 to 64 characters.")
    String password,

    @NotBlank(message = "Password confirmation is required.")
    @Size(max = 64, message = "Password confirmation is too long.")
    String passwordConfirmation) {
}
