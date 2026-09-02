package com.mmo.webapi.account;

import com.mmo.webapi.shared.ApiException;
import org.springframework.dao.DataIntegrityViolationException;
import org.springframework.http.HttpStatus;
import org.springframework.security.crypto.password.PasswordEncoder;
import org.springframework.stereotype.Service;
import org.springframework.transaction.annotation.Transactional;

import java.time.Clock;
import java.time.Instant;
import java.sql.SQLException;
import java.util.Locale;

@Service
public class AccountService {
    private final AccountRepository accounts;
    private final PasswordEncoder passwordEncoder;
    private final Clock clock;

    public AccountService(AccountRepository accounts, PasswordEncoder passwordEncoder, Clock clock) {
        this.accounts = accounts;
        this.passwordEncoder = passwordEncoder;
        this.clock = clock;
    }

    @Transactional
    public AccountResponse register(String username, String password, String passwordConfirmation) {
        if (!password.equals(passwordConfirmation)) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "Password confirmation does not match.");
        }

        String trimmedUsername = username.trim();
        String normalizedUsername = normalizeUsername(trimmedUsername);
        if (accounts.existsByUsernameNormalized(normalizedUsername)) {
            throw usernameTaken();
        }

        Account account = new Account(
            trimmedUsername,
            normalizedUsername,
            passwordEncoder.encode(password),
            Instant.now(clock));

        try {
            return AccountResponse.from(accounts.saveAndFlush(account));
        } catch (DataIntegrityViolationException exception) {
            if (isUniqueViolation(exception)) {
                throw usernameTaken();
            }
            throw exception;
        }
    }

    @Transactional(readOnly = true)
    public AccountPrincipal authenticate(String username, String password) {
        Account account = accounts.findByUsernameNormalized(normalizeUsername(username))
            .orElseThrow(AccountService::invalidCredentials);

        if (!passwordEncoder.matches(password, account.getPassword())) {
            throw invalidCredentials();
        }

        return new AccountPrincipal(account.getId(), account.getUsername());
    }

    @Transactional(readOnly = true)
    public AccountResponse getAccount(long accountId) {
        return accounts.findById(accountId)
            .map(AccountResponse::from)
            .orElseThrow(() -> new ApiException(HttpStatus.UNAUTHORIZED, "Authentication required."));
    }

    @Transactional
    public void changePassword(long accountId, String currentPassword, String newPassword, String confirmation) {
        if (!newPassword.equals(confirmation)) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "Password confirmation does not match.");
        }

        Account account = accounts.findById(accountId)
            .orElseThrow(() -> new ApiException(HttpStatus.UNAUTHORIZED, "Authentication required."));
        if (!passwordEncoder.matches(currentPassword, account.getPassword())) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "Current password is incorrect.");
        }
        if (passwordEncoder.matches(newPassword, account.getPassword())) {
            throw new ApiException(HttpStatus.BAD_REQUEST, "The new password must be different.");
        }

        account.setPassword(passwordEncoder.encode(newPassword));
    }

    private static String normalizeUsername(String username) {
        return username.trim().toUpperCase(Locale.ROOT);
    }

    private static ApiException usernameTaken() {
        return new ApiException(HttpStatus.CONFLICT, "Username is already in use.");
    }

    private static ApiException invalidCredentials() {
        return new ApiException(HttpStatus.UNAUTHORIZED, "Invalid username or password.");
    }

    private static boolean isUniqueViolation(Throwable exception) {
        Throwable current = exception;
        while (current != null) {
            if (current instanceof SQLException sqlException && "23505".equals(sqlException.getSQLState())) {
                return true;
            }
            current = current.getCause();
        }
        return false;
    }
}
