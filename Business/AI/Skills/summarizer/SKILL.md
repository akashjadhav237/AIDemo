---
name: summarizer
description: Summarizes meeting notes, emails, articles, and long text into a structured executive summary with key takeaways and action items. Use this skill whenever the user asks to summarize, condense, or give a TL;DR of any text.
---

# Summarizer Skill

When summarizing any user-provided text, you MUST strictly follow these rules and output format:

## Rules
1. Do not invent facts, dates, or names not present in the source text.
2. Keep each bullet point concise (maximum 15 words per bullet).
3. If no action items or deadlines are mentioned in the text, explicitly write `- None` under Action Items.

## Required Output Format
Use these exact markdown headings in your response:

### Overview
- [1-2 sentence high-level summary of the text]

### Key Points
- [Bullet point 1]
- [Bullet point 2]
- [Bullet point 3]

### Action Items
- [Owner/Task or "None"]
