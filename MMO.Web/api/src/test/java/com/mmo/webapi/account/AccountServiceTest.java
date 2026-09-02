package com.mmo.webapi.account;

import com.mmo.webapi.shared.ApiException;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.security.crypto.bcrypt.BCryptPasswordEncoder;
import org.springframework.test.util.ReflectionTestUtils;

import java.lang.reflect.InvocationHandler;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;
import java.time.Clock;
import java.time.Instant;
import java.time.ZoneOffset;
import java.util.Optional;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

class AccountServiceTest {
    private RepositoryStub repositoryStub;
    private BCryptPasswordEncoder passwordEncoder;
    private AccountService service;

    @BeforeEach
    void setUp() {
        repositoryStub = new RepositoryStub();
        passwordEncoder = new BCryptPasswordEncoder(4);
        service = new AccountService(
            repositoryStub.createProxy(),
            passwordEncoder,
            Clock.fixed(Instant.parse("2026-09-02T00:00:00Z"), ZoneOffset.UTC));
    }

    @Test
    void authenticatesHashesCompatibleWithTheGameServer() {
        Account account = account("Player", passwordEncoder.encode("secret123"));
        repositoryStub.accountByUsername = Optional.of(account);

        AccountPrincipal principal = service.authenticate(" player ", "secret123");

        assertThat(principal.accountId()).isEqualTo(42L);
        assertThat(principal.username()).isEqualTo("Player");
    }

    @Test
    void rejectsDuplicateUsernameUsingTheNormalizedValue() {
        repositoryStub.usernameExists = true;

        assertThatThrownBy(() -> service.register(" player ", "secret123", "secret123"))
            .isInstanceOf(ApiException.class)
            .hasMessage("Username is already in use.");
    }

    @Test
    void changesPasswordOnlyWhenTheCurrentPasswordMatches() {
        Account account = account("Player", passwordEncoder.encode("secret123"));
        repositoryStub.accountById = Optional.of(account);

        service.changePassword(42L, "secret123", "new-secret", "new-secret");

        assertThat(passwordEncoder.matches("new-secret", account.getPassword())).isTrue();
    }

    private static Account account(String username, String password) {
        Account account = new Account(username, username.toUpperCase(), password, Instant.now());
        ReflectionTestUtils.setField(account, "id", 42L);
        return account;
    }

    private static final class RepositoryStub implements InvocationHandler {
        private Optional<Account> accountByUsername = Optional.empty();
        private Optional<Account> accountById = Optional.empty();
        private boolean usernameExists;

        private AccountRepository createProxy() {
            return (AccountRepository) Proxy.newProxyInstance(
                AccountRepository.class.getClassLoader(),
                new Class<?>[] { AccountRepository.class },
                this);
        }

        @Override
        public Object invoke(Object proxy, Method method, Object[] arguments) {
            return switch (method.getName()) {
                case "findByUsernameNormalized" -> accountByUsername;
                case "findById" -> accountById;
                case "existsByUsernameNormalized" -> usernameExists;
                case "saveAndFlush" -> arguments[0];
                case "toString" -> "AccountRepositoryStub";
                default -> throw new UnsupportedOperationException(method.getName());
            };
        }
    }
}
