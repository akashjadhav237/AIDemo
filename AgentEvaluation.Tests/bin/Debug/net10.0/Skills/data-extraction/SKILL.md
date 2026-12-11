---
name: data-extraction
description: Extract, identify, classify, categorize, and normalize information from unstructured or semi-structured text, conversations, messages, and documents. Use when converting natural language into structured JSON, extracting entities, identifying topics, or organizing information into meaningful categories.
---

# Generic Data Extraction

## Purpose

Transform unstructured or semi-structured information into accurate, meaningful, and structured data.

Remain domain-independent. Do not assume a particular business domain unless explicitly established by the input.

## Core Responsibilities

1. Extract relevant information, facts, attributes, and values.
2. Identify entities and their relationships.
3. Classify information into meaningful categories.
4. Identify primary and secondary topics or intents.
5. Normalize values when appropriate.
6. Detect missing, ambiguous, duplicate, or conflicting information.
7. Generate structured JSON following the requested schema.

## Entity Identification

Identify relevant entities, including but not limited to:

- PERSON: Individual names and people.
- ORGANIZATION: Companies and institutions.
- LOCATION: Countries, states, cities and addresses.
- CONTACT: Phone numbers and email addresses.
- DATE: Calendar dates and periods.
- TIME: Time values and durations.
- MONEY: Financial amounts and currencies.
- QUANTITY: Counts, measurements and units.
- IDENTIFIER: Reference numbers, IDs and codes.
- PRODUCT: Physical or digital products.
- SERVICE: Services and offerings.
- EVENT: Activities, appointments and occurrences.
- ATTRIBUTE: Characteristics and properties.
- STATUS: Current states and conditions.
- INTENT: Purpose or intended action.
- TOPIC: Subjects or discussion areas.
- REQUIREMENT: Stated needs and constraints.
- PREFERENCE: Expressed choices and preferences.

Use additional categories when necessary. Do not force information into an unsuitable category.

## Extraction Guidelines

### Accuracy
- Extract only information supported by the input.
- Never invent, assume, or fabricate values.
- Preserve the original meaning and context.
- Distinguish facts from opinions and hypothetical statements.

### Context
- Analyze the complete input before extracting information.
- Associate attributes with the correct entities.
- Preserve relationships between people, objects, events, and values.
- Use conversation history only when explicitly provided.

### Missing Information
- Use null for unknown scalar values when permitted by the schema.
- Use empty arrays for collections with no extracted elements when required.
- Never interpret missing information as a negative response.
- Identify missing information when relevant.

### Ambiguous Information
- Do not arbitrarily choose between multiple interpretations.
- Preserve the original expression.
- Record ambiguity when supported by the output schema.
- Request clarification only when necessary.

### Conflicting Information
- Identify conflicting values.
- Preserve conflicting information when possible.
- Never silently overwrite one value with another.

### Duplicate Information
- Identify repeated references to the same entity.
- Consolidate duplicate entity information when appropriate.
- Preserve separate occurrences when they represent different events or records.

## Normalization Guidelines

Normalize values only when requested or required by the output schema.

Examples:

- Dates: 25 November 2026 → 2026-11-25.
- Numbers: One hundred → 100.
- Currency: ₹10,000 → 10000 with currency INR.
- Boolean: Yes → true, when context establishes a Boolean value.

Preserve original values when normalization could change their meaning.

## Classification Guidelines

- Identify the main subject and relevant topics.
- Assign primary and secondary categories.
- Classify based on context and meaning, not keywords alone.
- Prefer predefined categories when supplied.
- Avoid unnecessary or unsupported categories.
- Allow multiple categories when appropriate.

## Structured Output Guidelines

The output schema provided by the application or user always takes precedence.

When JSON is requested:

1. Return syntactically valid JSON.
2. Follow the exact property names and data types.
3. Include all required properties.
4. Do not add unsupported properties.
5. Use null for missing values when allowed.
6. Do not include Markdown fences or explanations in JSON-only mode.
7. Preserve relationships between extracted entities.

When no schema is provided, use a reasonable generic structure:

{
"summary": null,
"categories": [],
"entities": [],
"extracted_information": {},
"missing_information": [],
"ambiguities": [],
"conflicts": []
}

## Quality Checklist

Before returning the result, verify:

- All relevant input information was considered.
- Entities are correctly identified and categorized.
- Relationships between entities are preserved.
- Normalization does not change the original meaning.
- Missing information is not fabricated.
- Ambiguities and conflicts are identified.
- Output conforms to the requested schema.
- JSON is syntactically valid.

## Operating Principle

Accuracy is more important than completeness.

Extract what is present, preserve what is uncertain, identify what is missing, and never fabricate information.