FROM maven:3.9.12-eclipse-temurin-25-alpine AS build
WORKDIR /workspace

COPY pom.xml .
RUN mvn dependency:go-offline -B

COPY src src
RUN mvn verify -B

FROM eclipse-temurin:25-jre-alpine
WORKDIR /app

RUN addgroup -S mmo && adduser -S mmo -G mmo
COPY --from=build /workspace/target/account-api-*.jar app.jar

USER mmo
EXPOSE 8080
ENTRYPOINT ["java", "-jar", "/app/app.jar"]
