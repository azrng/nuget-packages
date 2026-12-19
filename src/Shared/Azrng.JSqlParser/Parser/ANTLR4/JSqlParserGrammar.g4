/**
 * JSqlParser ANTLR4 Parser — Core SQL subset
 * Migrated from JSqlParserCC.jjt (13,178 lines, ~400 productions)
 *
 * Phase 1: Core SQL (SELECT, INSERT, UPDATE, DELETE, CREATE/ALTER/DROP TABLE)
 * Phase 2: Advanced expressions, dialect features, full grammar
 */
parser grammar JSqlParserGrammar;

options {
    tokenVocab = JSqlParserGrammarLexer;
}

@header {
namespace Azrng.JSqlParser.Parser.ANTLR4;
}

// ══════════════════════════════════════════════
// Top-level entry points
// ══════════════════════════════════════════════

statements
    : statement (SEMICOLON statement)* SEMICOLON? EOF
    ;

expressionEntry
    : expression EOF
    ;

statement
    : createTriggerStatement
    | selectStatement
    | insertBulkStatement
    | insertStatement
    | multiInsertStatement
    | updateStatement
    | deleteStatement
    | mergeStatement
    | createTable
    | createView
    | createIndex
    | alterStatement
    | renameTableStatement
    | analyzeStatement
    | commentStatement
    | executeStatement
    | purgeStatement
    | alterViewStatement
    | alterSessionStatement
    | alterSystemStatement
    | alterSequenceStatement
    | createSynonymStatement
    | beginTransactionStatement
    | blockStatement
    | declareStatement
    | ifElseStatement
    | createFunctionStatement
    | dropStatement
    | truncateStatement
    | commitStatement
    | rollbackStatement
    | savepointStatement
    | useStatement
    | setStatement
    | resetStatement
    | showStatement
    | describeStatement
    | explainStatement
    | grantStatement
    | sessionStatement
    | lockStatement
    | createPolicy
    | createSequence
    | createSchema
    | createDatabaseStatement
    | refreshStatement
    | upsertStatement
    | tableStatement
    | exportDataStatement
    | exportStatement
    | importStatement
    | loadDataStatement
    | assertStatement
    | copyStatement
    | attachStatement
    | pragmaStatement
    | createMacroStatement
    | createRoleStatement
    | createDomainStatement
    | createExtensionStatement
    | createPublicationStatement
    | createSubscriptionStatement
    | createEventStatement
    | doStatement
    ;

// ─── T149 批次A：PG/MySQL DDL 族（简化透传版，结构化关键字段 + 尾部透传保 round-trip）───

// #2546/#2555 CREATE USER|ROLE|GROUP [IF NOT EXISTS] name[@host] [WITH attrs...]（属性透传）
createRoleStatement
    : CREATE (USER | ROLE | GROUP) (IF NOT EXISTS)? userAccount statementTail?
    ;

userAccount
    : accountPart (AT_SIGN accountPart)?
    ;

accountPart
    : identifier
    | QUOTED_IDENTIFIER
    | S_CHAR_LITERAL
    ;

// #2536 CREATE DOMAIN [IF NOT EXISTS] [schema.]name [AS] type [COLLATE ...] [DEFAULT ...] [约束透传]
createDomainStatement
    : CREATE DOMAIN (IF NOT EXISTS)? domainName (AS? dataType domainTail?)?
    ;

// COLLATE/DEFAULT/约束等类型后的剩余子句，透传保 round-trip
domainTail
    : ~(SEMICOLON | EOF)+
    ;

domainName
    : identifier (DOT identifier)*
    ;

// #2553 CREATE EXTENSION [IF NOT EXISTS] name [WITH] (SCHEMA x | VERSION x | CASCADE)*
createExtensionStatement
    : CREATE EXTENSION (IF NOT EXISTS)? identifier (WITH extensionOption+)?
    ;

extensionOption
    : SCHEMA identifier
    | VERSION (S_CHAR_LITERAL | identifier)
    | CASCADE
    ;

// #2554 CREATE PUBLICATION name [FOR ALL TABLES | FOR TABLE t1,t2] [WITH (...)]
createPublicationStatement
    : CREATE PUBLICATION identifier (FOR (ALL TABLES | TABLE tableList))? withTail?
    ;

tableList
    : table (COMMA table)*
    ;

// #2554 CREATE SUBSCRIPTION name CONNECTION 'conn' PUBLICATION pub1,pub2 [WITH (...)]
createSubscriptionStatement
    : CREATE SUBSCRIPTION identifier CONNECTION S_CHAR_LITERAL PUBLICATION identifierList withTail?
    ;

// #2548 MySQL CREATE [DEFINER = user@host] TRIGGER name (BEFORE|AFTER) ev ON t FOR EACH ROW [order] body
createTriggerStatement
    : CREATE (DEFINER EQUALS userAccount)?
      TRIGGER table (BEFORE | AFTER) (INSERT | UPDATE | DELETE) ON table
      FOR EACH ROW ((FOLLOWS | PRECEDES) table)?
      triggerBody
    ;

// 触发体：单语句或 BEGIN...END 块（透传透传二分实验：statement → triggerBody）
triggerBody
    : blockStatement
    | triggerSimpleStatement
    | statementTail   // 其余形态兜底透传
    ;

// 触发体常见单语句（直接引用底层语句规则，不经 statement 规则以避免间接左递归）
triggerSimpleStatement
    : insertStatement
    | updateStatement
    | deleteStatement
    | selectStatement
    | setStatement
    | declareStatement
    ;

// #2547 MySQL CREATE EVENT [IF NOT EXISTS] e ON SCHEDULE ... [ON COMPLETION ...] [status] [COMMENT] DO stmt
createEventStatement
    : CREATE EVENT (IF NOT EXISTS)? table eventScheduleClause?
      (ON COMPLETION (NOT)? PRESERVE)?
      (ENABLE | DISABLE (ON SLAVE)?)?
      (COMMENT S_CHAR_LITERAL)?
      DO statement
    ;

// 调度子句：AT expr | EVERY n unit [STARTS expr] [ENDS expr]（时间量与单位半结构化）
eventScheduleClause
    : ON SCHEDULE (
        AT expression
        | EVERY (LONG_VALUE | S_DOUBLE | S_CHAR_LITERAL) identifier (STARTS expression)? (ENDS expression)?
      )
    ;

// #2589 DO [LANGUAGE id] code —— PG 匿名块（$$...$$ 或 '...'），MySQL DO expr 走兜底透传
doStatement
    : DO LANGUAGE identifier (S_CHAR_LITERAL | S_DOLLAR_QUOTED_STRING)   // LANGUAGE 前置
    | DO (S_CHAR_LITERAL | S_DOLLAR_QUOTED_STRING) (LANGUAGE identifier)?   // LANGUAGE 后置/无
    | DO statementTail?                                                  // MySQL DO expr 等兜底
    ;

// ─── T149 批次D：DuckDB 语句族（COPY/ATTACH/PRAGMA/MACRO，尾部透传版）───

// COPY t TO 'file' (...) / COPY (SELECT ...) TO 'file' — 目标与选项透传
copyStatement
    : COPY (table | OPENING_PAREN selectStatement CLOSING_PAREN) (TO | FROM) statementTail?
    ;

// ATTACH 'file.db' [AS alias] — 透传
attachStatement
    : ATTACH statementTail?
    ;

// PRAGMA name[=value] / PRAGMA table_info('t') — 透传
pragmaStatement
    : PRAGMA statementTail?
    ;

// CREATE MACRO name(p) AS expr / CREATE MACRO m AS TABLE ... — 头部之后透传
createMacroStatement
    : CREATE MACRO statementTail?
    ;

// ─── T149 批次C：BigQuery 语句族 ───

// EXPORT DATA ['uri' | OPTIONS(...)| WITH CONNECTION ...] AS query — uri/选项透传，查询结构化
exportDataStatement
    : EXPORT DATA (S_CHAR_LITERAL | OPTIONS OPENING_PAREN parameterListItem (COMMA parameterListItem)* CLOSING_PAREN)*
      (AS)? selectStatement
    ;

// LOAD DATA [OVERWRITE] [INTO] ...（BigQuery 外表装载，整体透传）
loadDataStatement
    : LOAD DATA OVERWRITE? statementTail?
    ;

// ASSERT 条件 [AS 'msg']（BigQuery 语句形式；函数形式走 functionExpr）
assertStatement
    : ASSERT expression (AS S_CHAR_LITERAL)?
    ;

// 通用语句尾透传（到分号/文件尾为止；仅允许出现在产生式末尾）
statementTail
    : ~(SEMICOLON | EOF)+
    ;

// WITH 开头的选项尾透传（CREATE ROLE ... WITH / PUBLICATION ... WITH (...) 等）
withTail
    : WITH ~(SEMICOLON | EOF)+
    ;

// BEGIN WORK|TRANSACTION — 标准事务开始语句（PostgreSQL/MySQL，上游不支持，Azrng 增强）
// 仅匹配带 WORK/TRANSACTION 后缀的形式；裸 BEGIN 走 blockStatement（PL/SQL 块）以避免歧义
beginTransactionStatement
    : BEGIN (WORK | TRANSACTION)
    ;

// UPSERT / REPLACE / INSERT OR REPLACE（上游 Upsert）
upsertStatement
    : (UPSERT | REPLACE | INSERT OR REPLACE) INTO? table
      (OPENING_PAREN identifierList CLOSING_PAREN)?
      (SET assignmentItem (COMMA assignmentItem)*
      | VALUES valuesList
      | selectStatement
      )
      onDuplicateKey?
    ;

// PostgreSQL REFRESH MATERIALIZED VIEW [CONCURRENTLY] name [WITH [NO] DATA]
refreshStatement
    : REFRESH MATERIALIZED VIEW CONCURRENTLY? table (WITH NO? DATA)?
    ;

// ══════════════════════════════════════════════
// SELECT
// ══════════════════════════════════════════════

selectStatement
    : withClause? selectBody orderByClause? ksqlEmitClause? limitClause? offsetClause? fetchClause? forUpdateClause? isolationClause? forClauseSpec?
    | withClause? fromQuery
    ;

// DB2 WITH ISOLATION 隔离级别（UR/RS/RR/CS，大小写不敏感透传）
isolationClause
    : WITH IDENTIFIER
    ;

// SQL Server FOR CLAUSE（FOR BROWSE / FOR XML RAW|AUTO|EXPLICIT|PATH / FOR JSON AUTO|PATH），整体透传
forClauseSpec
    : FOR (BROWSE | forXmlJsonSpec)
    ;

// FOR XML/JSON 子句透传：FOR XML RAW|AUTO|EXPLICIT|PATH ... 或 FOR JSON AUTO|PATH ...
forXmlJsonSpec
    : (XML | JSON) ~(SEMICOLON | EOF)+
    ;

// ksqlDB EMIT CHANGES（ORDER BY 之后、LIMIT 之前）
ksqlEmitClause
    : EMIT CHANGES
    ;

// MySQL 8.2 TABLE 简写语句：TABLE name [ORDER BY] [LIMIT] [OFFSET]
tableStatement
    : TABLE table orderByClause? limitClause? offsetClause?
    ;

// Exasol EXPORT（简化透传版，BL-19a）：EXPORT [table (cols) | (select)] INTO <destination>
exportStatement
    : EXPORT (table (OPENING_PAREN identifierList CLOSING_PAREN)? | OPENING_PAREN selectStatement CLOSING_PAREN) INTO exportDestination
    ;

// destination 透传：匹配到语句结束（非分号、非 EOF 的任意字符序列）
exportDestination
    : ~(SEMICOLON | EOF)+
    ;

// Exasol IMPORT（简化透传版，BL-19a）：IMPORT [INTO table (cols)] FROM <source>
importStatement
    : IMPORT (INTO table (OPENING_PAREN identifierList CLOSING_PAREN)?)? FROM importSource
    ;

// source 透传：匹配到语句结束
importSource
    : ~(SEMICOLON | EOF)+
    ;

withClause
    : WITH RECURSIVE? withItem (COMMA withItem)*
    ;

withItem
    : identifier (OPENING_PAREN identifierList CLOSING_PAREN)? AS (MATERIALIZED | NOT MATERIALIZED)? OPENING_PAREN (selectStatement | insertStatement | updateStatement | deleteStatement) CLOSING_PAREN withSearchClause? withCycleClause?
    | withFunctionDeclaration
    ;

// 标准递归 CTE 环检测子句（#2566）：CYCLE cols SET markcol [TO mark DEFAULT nomark] USING pathcol
// USING 必填、TO/DEFAULT 成对可选，对齐上游 WithCycleClause
withCycleClause
    : CYCLE identifierList SET identifier (TO expression DEFAULT expression)? USING identifier
    ;

// WITH FUNCTION 内联函数声明（SQL 标准新语法）：FUNCTION name(params) RETURNS type RETURN expr
withFunctionDeclaration
    : FUNCTION identifier (OPENING_PAREN withFunctionParameterList? CLOSING_PAREN)? RETURNS dataType RETURN expression
    ;

withFunctionParameterList
    : withFunctionParameter (COMMA withFunctionParameter)*
    ;

withFunctionParameter
    : identifier dataType
    ;

// 标准递归 CTE 序列化子句：SEARCH BREADTH|DEPTH FIRST BY cols SET seqcol（对齐上游 WithSearchClause）
withSearchClause
    : SEARCH (BREADTH | DEPTH) FIRST BY identifierList SET identifier
    ;

selectBody
    : plainSelect (setOperator plainSelect)*
    | valuesClause (setOperator valuesClause)*
    ;

// VALUES 表构造器：VALUES (1,2),(3,4)，复用 INSERT 的 valuesList/valuesItem 规则
valuesClause
    : VALUES valuesList
    ;

plainSelect
    : SELECT (ORACLE_HINT | ORACLE_HINT_ML)? topClause? informixSkipFirstClause? (DISTINCT distinctOnClause? | DISTINCTROW | ALL)? selectColumnList
      intoClause?
      fromClause?
      ksqlWindowClause?
      whereClause?
      preferringClause?
      connectByClause?
      groupByClause?
      havingClause?
      windowClause?
      qualifyClause?
      (INTO OUTFILE S_CHAR_LITERAL outfileTail? | INTO DUMPFILE S_CHAR_LITERAL)?
      optimizeForClause?
      optionClause?
    ;

// SQL Server 查询级 OPTION 提示：OPTION (MAXRECURSION 2, HASH JOIN, ...)
// 提示内容方言差异大，整体透传文本保 round-trip
optionClause
    : OPTION OPENING_PAREN optionHint (COMMA optionHint)* CLOSING_PAREN
    ;

optionHint
    : ~(COMMA | CLOSING_PAREN | SEMICOLON)+
    ;

// PostgreSQL DISTINCT ON (cols)
distinctOnClause
    : ON OPENING_PAREN selectColumnList CLOSING_PAREN
    ;

setOperator
    : UNION (ALL | DISTINCT)? CORRESPONDING?
    | INTERSECT (ALL | DISTINCT)? CORRESPONDING?
    | EXCEPT (ALL | DISTINCT)? CORRESPONDING?
    | MINUS_KW (ALL | DISTINCT)? CORRESPONDING?
    ;

// Informix SKIP n / FIRST n 量词（SELECT 关键字后）
informixSkipFirstClause
    : SKIP_KW expression FIRST expression
    | SKIP_KW expression
    | FIRST expression
    ;

// DB2 OPTIMIZE FOR n ROWS
optimizeForClause
    : OPTIMIZE FOR LONG_VALUE ROWS
    ;

selectColumnList
    : selectItem (COMMA selectItem)*
    ;

selectItem
    : OPENING_PAREN expression CLOSING_PAREN DOT MULTIPLY   // PostgreSQL 行展开 (expr).*
    | COLUMNS OPENING_PAREN expression CLOSING_PAREN columnsTransformer*   // #2631/#2635 ClickHouse COLUMNS(...) 变换
    | expression (AS? alias)?
    | MULTIPLY
    | identifier DOT MULTIPLY
    ;

// #2631/#2635 COLUMNS(...) 的 APPLY/EXCEPT/REPLACE 变换器（可组合）
columnsTransformer
    : APPLY expression
    | EXCEPT (OPENING_PAREN identifierList CLOSING_PAREN | identifier)
    | REPLACE selectItem (COMMA selectItem)*
    ;

topClause
    : TOP (OPENING_PAREN expression CLOSING_PAREN | LONG_VALUE) PERCENT? (WITH TIES)?
    ;

intoClause
    : INTO parameter (COMMA parameter)*
    | INTO (TEMPORARY | TEMP | UNLOGGED)? table (OPENING_PAREN identifierList CLOSING_PAREN)?
    | INTO OUTFILE S_CHAR_LITERAL outfileTail?
    | INTO DUMPFILE S_CHAR_LITERAL
    ;

// MySQL OUTFILE 格式化子句（CHARACTER SET / FIELDS / LINES，DUMPFILE 不支持）
outfileTail
    : CHARACTER SET (identifier | BINARY) outfileFieldsClause? (LINES outfileLinesClause)?
    | outfileFieldsClause (LINES outfileLinesClause)?
    | LINES outfileLinesClause
    ;

outfileFieldsClause
    : (FIELDS | COLUMNS)
      (TERMINATED BY S_CHAR_LITERAL)?
      (OPTIONALLY? ENCLOSED BY S_CHAR_LITERAL)?
      (ESCAPED BY S_CHAR_LITERAL)?
    ;

outfileLinesClause
    : (STARTING BY S_CHAR_LITERAL)? (TERMINATED BY S_CHAR_LITERAL)?
    ;

fromClause
    : FROM fromItem (COMMA fromItem)*
    ;

fromItem
    : tableOrSubquery joinClause*
    ;

tableOrSubquery
    : table alias? sqlServerHints? mySqlIndexHint? tableSampleClause? pivotClause? timeTravelClause? matchRecognize?   // #2634 MATCH_RECOGNIZE 表后缀
    | xmlTable alias?   // PostgreSQL XMLTABLE(...) 表函数
    | UNNEST OPENING_PAREN expression CLOSING_PAREN alias? (WITH OFFSET (AS? identifier)?)?   // #2642 BigQuery UNNEST [AS alias] [WITH OFFSET [AS col]]
    | tableFunction (WITH ORDINALITY)? alias? (OPENING_PAREN columnList CLOSING_PAREN)?   // PG: func() WITH ORDINALITY ARR(item, pos)
    | ROWS FROM OPENING_PAREN tableFunction (COMMA tableFunction)* CLOSING_PAREN alias? (OPENING_PAREN columnList CLOSING_PAREN)?   // PG ROWS FROM (...)
    | subSelect
    | jsonTable alias?
    | OPENING_PAREN fromItem CLOSING_PAREN alias?
    | LATERAL subSelect alias?
    ;

// Hive/Spark LATERAL VIEW [OUTER] generator_function() [tableAlias] AS colAlias (COMMA colAlias)*
lateralViewClause
    : LATERAL VIEW OUTER? functionExpr identifier? AS identifier (COMMA identifier)*
    ;

// Snowflake 时间旅行（AT/BEFORE (TIMESTAMP|OFFSET|STATEMENT => expr)）
timeTravelClause
    : (AT | BEFORE) OPENING_PAREN (TIMESTAMP | OFFSET | STATEMENT) ARROW expression CLOSING_PAREN
    ;

// PIVOT / UNPIVOT 子句（FROM 子句行列转换）
pivotClause
    : PIVOT XML? OPENING_PAREN functionExpr (COMMA functionExpr)* FOR columnList IN OPENING_PAREN expressionList CLOSING_PAREN CLOSING_PAREN alias?
    | UNPIVOT (INCLUDE NULLS)? OPENING_PAREN columnList FOR columnList IN OPENING_PAREN expressionList CLOSING_PAREN CLOSING_PAREN alias?
    ;

columnList
    : identifier (COMMA identifier)*
    ;

// 表函数：identifier(args) 作 FromItem（如 generate_series(1,10)）
tableFunction
    : identifier OPENING_PAREN (DISTINCT? expressionList | MULTIPLY)? CLOSING_PAREN
    ;

// TABLESAMPLE 子句（FROM 子句采样）
tableSampleClause
    : TABLESAMPLE (BERNOULLI | SYSTEM)? OPENING_PAREN expression CLOSING_PAREN PERCENT?
    ;

// 时间旅行子句（Snowflake AT/BEFORE）当前因 AT/BEFORE 与 alias 歧义未接线
// （ANTLR 无上下文 lexer 无法区分 AT 是时间旅行还是 identifier alias）
// timeTravelClause 类已保留供未来用 lexer 状态机或语义谓词时接线

// SQL Server 表提示：WITH (INDEX(name) | NOLOCK | ...)，出现在表后
sqlServerHints
    : WITH OPENING_PAREN sqlServerHint (COMMA sqlServerHint)* CLOSING_PAREN
    ;

sqlServerHint
    : INDEX OPENING_PAREN identifier CLOSING_PAREN
    | NOLOCK
    ;

// MySQL 索引提示：USE|IGNORE|FORCE INDEX|KEY [FOR JOIN|ORDER BY|GROUP BY] (idx1, idx2, ...)
mySqlIndexHint
    : (USE | IGNORE | FORCE) (INDEX | KEY) (FOR (JOIN | ORDER BY | GROUP BY))? OPENING_PAREN identifier (COMMA identifier)* CLOSING_PAREN
    ;

subSelect
    : OPENING_PAREN selectStatement CLOSING_PAREN alias?
    ;

jsonTable
    : JSON_TABLE OPENING_PAREN expression (FORMAT JSON)?
      (COMMA S_CHAR_LITERAL)?
      (PASSING jsonTablePassingItem (COMMA jsonTablePassingItem)*)?
      (TYPE OPENING_PAREN (STRICT | LAX) CLOSING_PAREN)?
      (jsonTableBehavior ON EMPTY_KW)?
      (jsonTableBehavior ON ERROR)?
      COLUMNS OPENING_PAREN jsonTableColumn (COMMA jsonTableColumn)* CLOSING_PAREN
      (jsonTablePlanClause)?
      CLOSING_PAREN
    ;

// JSON_TABLE ON EMPTY / ON ERROR 行为（ERROR/NULL/EMPTY/TRUE/FALSE/DEFAULT expr）
jsonTableBehavior
    : ERROR
    | NULL
    | TRUE
    | FALSE
    | EMPTY_KW (ARRAY | OBJECT)?
    | DEFAULT expression
    ;

// JSON_TABLE PLAN [DEFAULT] (plan_expr) Oracle 计划子句
jsonTablePlanClause
    : PLAN (DEFAULT)? OPENING_PAREN jsonTablePlanExpression CLOSING_PAREN
    ;

jsonTablePlanExpression
    : jsonTablePlanTerm ((COMMA | INNER | OUTER | CROSS | UNION) jsonTablePlanTerm)*
    ;

jsonTablePlanTerm
    : identifier
    | OPENING_PAREN jsonTablePlanExpression CLOSING_PAREN
    | expression
    ;

jsonTablePassingItem
    : expression AS identifier
    ;

// #2634 MATCH_RECOGNIZE 行模式识别（SQL:2016 行模式匹配）
// PARTITION BY / ORDER BY / MEASURES 结构化；PATTERN 变量表达式递归解析（原文透传保 round-trip）
matchRecognize
    : MATCH_RECOGNIZE OPENING_PAREN
      (PARTITION BY expression (COMMA expression)*)?
      orderByClause?
      (MEASURES selectColumnList)?
      (ONE ROW (PER MATCH)? | ALL ROWS (PER MATCH)?)?
      (AFTER MATCH SKIP_KW? matchRecognizeSkip)?
      (PATTERN_KW OPENING_PAREN patternExpression CLOSING_PAREN)?
      (SUBSET subsetDefinition (COMMA subsetDefinition)*)?
      (DEFINE identifier AS expression (COMMA identifier AS expression)*)?
      CLOSING_PAREN
      (AS? identifier)?
    ;

// PATTERN 变量表达式：'|' 分支 + 顺序因子 + 量词 + 括号分组 + ^ $ 锚点
// 量词限定 * + ? 与 {n}/{n,}/{n,m} 形式
patternExpression
    : patternSequence (PIPE patternSequence)*
    ;

patternSequence
    : patternFactor+
    ;

patternFactor
    : patternPrimary (MULTIPLY | PLUS | QUESTION_MARK | patternBraceQuantifier)?
    ;

patternBraceQuantifier
    : LBRACE LONG_VALUE (COMMA (LONG_VALUE)?)? RBRACE
    ;

patternPrimary
    : identifier
    | OPENING_PAREN patternExpression CLOSING_PAREN
    | CARET
    | DOLLAR
    ;

// AFTER MATCH 跳过子句
matchRecognizeSkip
    : PAST LAST ROW
    | NEXT ROW
    | TO (FIRST | LAST) identifier
    | FIRST identifier
    | LAST identifier
    ;

// SUBSET s1 = (a, b)
subsetDefinition
    : identifier EQUALS OPENING_PAREN identifierList CLOSING_PAREN
    ;

// PostgreSQL XMLTABLE 行集函数：
//   XMLTABLE(xpath_row_query PASSING expr [, ...] [COLUMNS (col_def, ...)])
xmlTable
    : XMLTABLE OPENING_PAREN
      (xmlNamespacesClause COMMA)?                      // 可选 XMLNAMESPACES(...) 前缀
      S_CHAR_LITERAL                                    // 行 XPath 查询串（如 '//ROWS/ROW'）
      (PASSING expression (COMMA expression)*)?         // PASSING data [, ...]
      (COLUMNS OPENING_PAREN xmlTableColumn (COMMA xmlTableColumn)* CLOSING_PAREN)?
      CLOSING_PAREN
    ;

// XMLTABLE 命名空间声明：XMLNAMESPACES('uri' AS prefix, ..., DEFAULT 'uri')
xmlNamespacesClause
    : XMLNAMESPACES OPENING_PAREN xmlNamespaceItem (COMMA xmlNamespaceItem)* CLOSING_PAREN
    ;

xmlNamespaceItem
    : S_CHAR_LITERAL AS identifier    // 'uri' AS prefix
    | DEFAULT S_CHAR_LITERAL          // DEFAULT 'uri'
    ;

// XMLTABLE 列定义：name [datatype] [PATH 'xpath'] [DEFAULT expr]  或  name FOR ORDINALITY
xmlTableColumn
    : identifier FOR ORDINALITY
    | identifier colDataType (PATH S_CHAR_LITERAL)? (DEFAULT expression)?
    ;

jsonTableColumn
    : NESTED PATH S_CHAR_LITERAL COLUMNS OPENING_PAREN jsonTableColumn (COMMA jsonTableColumn)* CLOSING_PAREN
    | identifier FOR ORDINALITY
    | identifier dataType
      (EXISTS)?
      (PATH S_CHAR_LITERAL)?
      (FORMAT JSON (ENCODING identifier)?)?
      (jsonWrapperClause)?
      (jsonQuotesClause)?
      ((ALLOW | DISALLOW) SCALARS)?
      (jsonTableBehavior ON EMPTY_KW)?
      (jsonTableBehavior ON ERROR)?
    ;

joinClause
    : GLOBAL? (ANY | ALL)? joinType? joinHint? JOIN FETCH? tableOrSubquery ksqlJoinWindowClause? joinCondition?
    | NATURAL joinType? JOIN tableOrSubquery
    | CROSS JOIN tableOrSubquery
    | STRAIGHT_JOIN tableOrSubquery joinCondition?
    | ARRAY JOIN arrayJoinItem (COMMA arrayJoinItem)*          // #2482 ClickHouse ARRAY JOIN
    | LEFT ARRAY JOIN arrayJoinItem (COMMA arrayJoinItem)*     // #2482 LEFT ARRAY JOIN
    | lateralViewClause          // Hive/Spark LATERAL VIEW [OUTER] function() AS col（接在表后，语义类似 join）
    ;

// #2482 ARRAY JOIN 项：表达式 [AS alias]（数组展开为多行）
arrayJoinItem
    : expression (AS? identifier)?
    ;

// ksqlDB 流式 JOIN WITHIN 窗口：WITHIN (n unit) 或 WITHIN (n unit, n unit)
ksqlJoinWindowClause
    : WITHIN OPENING_PAREN LONG_VALUE ksqlTimeUnit (COMMA LONG_VALUE ksqlTimeUnit)? CLOSING_PAREN
    ;

// SQL Server Join 提示：LOOP/HASH/MERGE（强制连接策略），对齐上游 JoinHint
joinHint
    : LOOP | HASH | MERGE
    ;

joinType
    : INNER
    | LEFT OUTER?
    | RIGHT OUTER?
    | FULL OUTER?
    | SEMI
    | ANTI   // #2643 DuckDB ANTI JOIN
    ;

joinCondition
    : ON expression (ON expression)*
    | USING OPENING_PAREN identifierList CLOSING_PAREN
    ;

whereClause
    : WHERE expression
    ;

// Oracle 层次查询：START WITH expr CONNECT BY [NOCYCLE] expr 或 CONNECT BY [NOCYCLE] expr [START WITH expr]
connectByClause
    : START WITH expression CONNECT BY NOCYCLE? expression
    | CONNECT BY NOCYCLE? expression (START WITH expression)?
    ;

groupByClause
    : GROUP BY groupByColumn (COMMA groupByColumn)* (WITH ROLLUP)?
    | GROUP BY GROUPING identifier OPENING_PAREN groupingSetItem (COMMA groupingSetItem)* CLOSING_PAREN
    | GROUP BY groupByRollupCubeList
    ;

// GROUP BY 单项：表达式 + 可选 ASC/DESC（MySQL/SQL Server 扩展）
groupByColumn
    : expression (ASC | DESC)?
    ;

// ROLLUP(a,b)/CUBE(a,b) 列表，可与普通表达式混用
groupByRollupCubeList
    : groupByRollupCubeItem (COMMA groupByRollupCubeItem)*
    ;

groupByRollupCubeItem
    : ROLLUP OPENING_PAREN expression (COMMA expression)* CLOSING_PAREN
    | CUBE OPENING_PAREN expression (COMMA expression)* CLOSING_PAREN
    | expression
    ;

// GROUPING SETS 单项：(a, b) 或 a 或 ()（空集合=总计行）
groupingSetItem
    : OPENING_PAREN (expression (COMMA expression)*)? CLOSING_PAREN
    | expression
    ;

havingClause
    : HAVING expression
    ;

windowClause
    : WINDOW windowItem (COMMA windowItem)*
    ;

// ksqlDB 流式窗口：WINDOW HOPPING/TUMBLING/SESSION (...)（FROM/JOIN 之后、WHERE 之前）
ksqlWindowClause
    : WINDOW ksqlWindowSpec
    ;

ksqlWindowSpec
    : HOPPING OPENING_PAREN SIZE LONG_VALUE ksqlTimeUnit COMMA ADVANCE BY LONG_VALUE ksqlTimeUnit CLOSING_PAREN
    | TUMBLING OPENING_PAREN SIZE LONG_VALUE ksqlTimeUnit CLOSING_PAREN
    | SESSION OPENING_PAREN LONG_VALUE ksqlTimeUnit CLOSING_PAREN
    ;

// ksqlDB 时间单位：接受单数保留字（DAY/HOUR/MINUTE/SECOND）和复数/其他形式（IDENTIFIER，如 DAYS/HOURS/MILLISECONDS）
ksqlTimeUnit
    : DAY | HOUR | MINUTE | SECOND | IDENTIFIER
    ;

windowItem
    : identifier AS windowSpecification
    ;

windowSpecification
    : OPENING_PAREN
      (PARTITION BY expression (COMMA expression)*)?
      orderByClause?
      windowFrame?
      CLOSING_PAREN
    ;

windowFrame
    : (ROWS | RANGE | GROUPS)
      ( windowFrameBound
      | BETWEEN windowFrameBound AND windowFrameBound
      )
      (EXCLUDE (CURRENT ROW | GROUP | TIES | NO OTHERS))?
    ;

windowFrameBound
    : UNBOUNDED PRECEDING
    | UNBOUNDED FOLLOWING
    | CURRENT ROW
    | expression PRECEDING
    | expression FOLLOWING
    ;

qualifyClause
    : QUALIFY expression
    ;

forUpdateClause
    : FOR forMode (OF table (COMMA table)*)? (WAIT LONG_VALUE)? (NOWAIT | SKIP_KW LOCKED)? orderByClause?
    ;

forMode
    : NO KEY UPDATE
    | KEY SHARE
    | READ ONLY
    | FETCH ONLY
    | UPDATE
    | SHARE
    ;

preferringClause
    : PREFERRING preferenceTerm (PARTITION BY expressionList)?
    ;

preferenceTerm
    : PLUS_KW preferenceTerm
    | PRIOR TO preferenceTerm
    | HIGH expression
    | LOW expression
    | INVERSE_KW OPENING_PAREN expression CLOSING_PAREN
    | OPENING_PAREN expression CLOSING_PAREN
    ;

orderByClause
    : ORDER BY orderByItem (COMMA orderByItem)* interpolateClause?
    ;

orderByItem
    : expression (COLLATE (S_CHAR_LITERAL | QUOTED_IDENTIFIER))? (ASC | DESC)? (NULLS (FIRST | LAST))? (WITH ROLLUP)?
      withFillClause?   // #2469 ClickHouse ORDER BY ... WITH FILL
    ;

// #2469 ClickHouse WITH FILL [FROM e] [TO e] [STEP e] [STALENESS e]（间隙填充）
withFillClause
    : WITH FILL (FROM expression)? (TO expression)? (STEP expression)? (STALENESS expression)?
    ;

// #2469 ClickHouse INTERPOLATE ([col [AS expr], ...])（相邻行插值），位于 ORDER BY 后 LIMIT 前
interpolateClause
    : INTERPOLATE (OPENING_PAREN (interpolateElement (COMMA interpolateElement)*)? CLOSING_PAREN)?
    ;

interpolateElement
    : identifier (AS expression)?
    ;

limitClause
    : LIMIT (ALL | expression (COMMA expression)?) (BY expressionList)?
    ;

offsetClause
    : OFFSET expression (ROW | ROWS)?
    ;

fetchClause
    : FETCH (FIRST | NEXT) (expression | PERCENT)? (ROW | ROWS) (ONLY | WITH TIES)
    ;

// ══════════════════════════════════════════════
// INSERT
// ══════════════════════════════════════════════

// #2033 SQL Server INSERT BULK table [(col type, ...)] [WITH (opt=val, ...)]
// 放在 insertStatement 之前，避免 INSERT 后 BULK 被误判
insertBulkStatement
    : INSERT BULK table
      (OPENING_PAREN bulkColumnDef (COMMA bulkColumnDef)* CLOSING_PAREN)?
      (WITH OPENING_PAREN bulkWithItem (COMMA bulkWithItem)* CLOSING_PAREN)?
    ;

bulkColumnDef
    : identifier dataType (COLLATE identifier)?
    ;

bulkWithItem
    : identifier (EQUALS (identifier | LONG_VALUE | TRUE | FALSE | OFF | ON))?
    ;

insertStatement
    // Hive/Spark INSERT OVERWRITE [TABLE] t [PARTITION (...)] SELECT ...
    : INSERT OVERWRITE TABLE? table
      (PARTITION OPENING_PAREN partitionAssignment (COMMA partitionAssignment)* CLOSING_PAREN)?
      ( VALUES valuesList | selectStatement )
    | INSERT (LOW_PRIORITY | DELAYED | HIGH_PRIORITY)? IGNORE? INTO? table (OPENING_PAREN identifierList CLOSING_PAREN)?
      (OVERRIDING (USER | SYSTEM) VALUE)?   // #2569 SQL 标准/PG 身份列覆盖
      outputClause?
      ( VALUES valuesList
      | SET assignmentItem (COMMA assignmentItem)*
      | selectStatement
      | DEFAULT VALUES
      )
      onDuplicateKey?
      onConflictClause?
      returningClause?
    ;

// Hive PARTITION (col='val', col2=expr)
partitionAssignment
    : identifier (EQUALS expression)?
    ;

// MSSQL OUTPUT 子句：OUTPUT selectItems [INTO @var | table [(cols)]]，透传保 round-trip
outputClause
    : OUTPUT selectColumnList (INTO table (OPENING_PAREN identifierList CLOSING_PAREN)?)?
    ;

// PostgreSQL ON CONFLICT [(cols) | ON CONSTRAINT name] DO NOTHING | DO UPDATE SET ...
// 参考 https://www.postgresql.org/docs/current/sql-insert.html
onConflictClause
    : ON CONFLICT insertConflictTarget? insertConflictAction
    ;

insertConflictTarget
    : OPENING_PAREN identifier (COMMA identifier)* CLOSING_PAREN whereClause?
    | ON CONSTRAINT identifier
    ;

insertConflictAction
    : DO NOTHING
    | DO UPDATE SET assignmentItem (COMMA assignmentItem)* whereClause?
    ;

// Oracle INSERT ALL / INSERT FIRST with WHEN branches
// 上游 commit 4f982e74 / issue #2394
multiInsertStatement
    : INSERT (ALL | FIRST) multiInsertBranch+ selectStatement
    ;

multiInsertBranch
    : (WHEN expression THEN | ELSE)? multiInsertClause+
    ;

multiInsertClause
    : INTO table (OPENING_PAREN identifierList CLOSING_PAREN)?
      (VALUES valuesList | selectStatement)
    ;

valuesList
    : valuesItem (COMMA valuesItem)*
    ;

valuesItem
    : OPENING_PAREN expression (COMMA expression)* CLOSING_PAREN
    ;

onDuplicateKey
    : ON DUPLICATE KEY UPDATE NOTHING
    | ON DUPLICATE KEY UPDATE assignmentItem (COMMA assignmentItem)* whereClause?
    ;

// ══════════════════════════════════════════════
// UPDATE
// ══════════════════════════════════════════════

updateStatement
    : UPDATE LOW_PRIORITY? IGNORE? table alias? joinClause* SET assignmentItem (COMMA assignmentItem)*
      (FROM fromItem)?
      whereClause?
      returningClause?
      orderByClause?
      limitClause?
    ;

assignmentItem
    : assignmentTarget (COMMA assignmentTarget)* EQUALS expression
    ;

assignmentTarget
    : identifier (DOT identifier)*
    ;

// ══════════════════════════════════════════════
// DELETE
// ══════════════════════════════════════════════

deleteStatement
    : DELETE LOW_PRIORITY? QUICK? IGNORE? (identifierList FROM)? FROM? table alias?
      (USING fromItem (COMMA fromItem)*)?
      whereClause?
      returningClause?
      orderByClause?
      limitClause?
    ;

// ══════════════════════════════════════════════
// MERGE
// ══════════════════════════════════════════════

mergeStatement
    : MERGE INTO? table alias? USING fromItem ON expression
      mergeWhenClause+
      returningClause?
    ;

// #2421/#2480：WHEN NOT MATCHED 可带 BY TARGET（默认，只配 INSERT）或 BY SOURCE（只配 UPDATE/DELETE），
// 配对校验在 VisitMergeStatement 中完成（对齐上游 MergeSide.validatePairing）
mergeWhenClause
    : WHEN MATCHED (AND expression)? THEN (UPDATE SET assignmentItem (COMMA assignmentItem)* | DELETE)
    | WHEN NOT MATCHED (BY identifier)? (AND expression)?
      THEN ( INSERT (OPENING_PAREN identifierList CLOSING_PAREN)? VALUES valuesItem
           | UPDATE SET assignmentItem (COMMA assignmentItem)*
           | DELETE )
    ;

// ══════════════════════════════════════════════
// CREATE TABLE
// ══════════════════════════════════════════════

createTable
    : CREATE (OR REPLACE)? UNLOGGED? createOption* TABLE (IF NOT EXISTS)? table
      ( OPENING_PAREN
          ( simpleColumnNames
          | createTableDefinition (COMMA createTableDefinition)*
          )
        CLOSING_PAREN
      )?
      createParameter*               // 表级选项（ENGINE/CHARSET/ORDER BY/SAMPLE BY 等），透传为字符串
      tablePartitionClause?          // #1668 MySQL PARTITION BY ... (PARTITION ...)
      (ON (PRIMARY | QUOTED_IDENTIFIER | identifier))?  // #2020 SQL Server ON PRIMARY / filegroup
      rowMovementClause?             // Oracle ENABLE/DISABLE ROW MOVEMENT
      (AS selectStatement)?
      (LIKE table likeOption*)?
      (COMMA spannerInterleaveIn)?
    ;

// #1668 MySQL/Oracle 表分区：PARTITION BY method [(partition_definition, ...)]
// 必须独立产生式，避免 createParameter 把 PARTITION 原子吃掉后无法匹配分区定义列表
tablePartitionClause
    : PARTITION BY partitionByMethod
      (OPENING_PAREN partitionDef (COMMA partitionDef)* CLOSING_PAREN)?
    ;

partitionByMethod
    : RANGE COLUMNS? OPENING_PAREN expressionList CLOSING_PAREN
    | identifier? HASH OPENING_PAREN expressionList CLOSING_PAREN partitionsCount?
    | identifier? KEY OPENING_PAREN expressionList CLOSING_PAREN partitionsCount?
    | identifier COLUMNS? OPENING_PAREN expressionList CLOSING_PAREN partitionsCount?  // LIST / LIST COLUMNS
    ;

// PARTITIONS n（PARTITIONS 为普通标识符）
partitionsCount
    : identifier LONG_VALUE
    ;

// CREATE 关键字之后的选项（GLOBAL/TEMPORARY/TEMP/EXTERNAL）
createOption
    : GLOBAL | TEMPORARY | TEMP | EXTERNAL
    ;

// 仅列名形式：CREATE TABLE t (c1, c2) AS SELECT
simpleColumnNames
    : identifier (COMMA identifier)*
    ;

createTableDefinition
    : columnDefinition
    | tableConstraint
    ;

// 列定义：类型后可跟 unsigned/IDENTITY/NOT NULL 等规格（顺序不限，对齐 MySQL/SQL Server 混用）
columnDefinition
    : identifier colDataType columnSpecItem*
    ;

// 列规格：结构化约束 / 类型修饰 / 透传选项
columnSpecItem
    : columnConstraint
    | UNSIGNED
    | SIGNED
    | ZEROFILL
    | createParameter
    ;

// 列数据类型，对齐上游 ColDataType 产生式。
// ARRAY<T> 用尖括号（对齐上游 DataType() ARRAY 分支，整体压成扁平字符串）
// STRUCT(x INT, y STRING) 用圆括号（对齐上游 ColDataType() STRUCT 分支，字段进 ArgumentsStringList）
// 两者均递归 colDataType，支持 ARRAY<ARRAY<T>> / STRUCT(x ARRAY<T>) 嵌套
colDataType
    : ARRAY MINOR_THAN colDataType GREATER_THAN
    | STRUCT OPENING_PAREN structColField (COMMA structColField)* CLOSING_PAREN
    | dataType (arrayDimension)* (timeZoneSuffix)?    // 普通类型 + PostgreSQL 数组维度 int[5] + TIME ZONE 后缀
    ;

// PostgreSQL 数组维度：[] 或 [n]，带尺寸时 n 进 ArrayData
arrayDimension
    : LBRACKET LONG_VALUE? RBRACKET
    ;

// TIMESTAMP WITH/WITHOUT [LOCAL] TIME ZONE 后缀（对齐上游 DT_ZONE special-sequence）
timeZoneSuffix
    : (WITH | WITHOUT) LOCAL? TIME ZONE
    ;

// STRUCT 字段：字段名 类型（类型递归 colDataType 支持嵌套 ARRAY/STRUCT）
structColField
    : identifier colDataType
    ;

// 数据类型参数：支持 LONG_VALUE / MAX / 标识符 / 字符串字面量（如 set('a','b')），对齐上游
dataTypeArgument
    : LONG_VALUE | MAX | identifier | S_CHAR_LITERAL
    ;

dataType
    : CHARACTER VARYING (OPENING_PAREN dataTypeArgument (COMMA dataTypeArgument)* CLOSING_PAREN)?   // SQL 标准 character varying(n)
    | SET (OPENING_PAREN dataTypeArgument (COMMA dataTypeArgument)* CLOSING_PAREN)?   // MySQL set('a','b')，SET 是保留 token 需显式分支
    | INTERVAL intervalField (TO intervalField)?   // PostgreSQL: interval hour to minute / interval day to second(6)
    | identifier (DOT identifier)? (OPENING_PAREN dataTypeArgument (COMMA dataTypeArgument)* CLOSING_PAREN)?
    | dataTypeKeyword (OPENING_PAREN dataTypeArgument (COMMA dataTypeArgument)* CLOSING_PAREN)?
    ;

// PostgreSQL interval 限定字段（含可选精度，仅 SECOND / 尾字段可带 (p)）
intervalField
    : (YEAR | MONTH | DAY | HOUR | MINUTE | SECOND) (OPENING_PAREN LONG_VALUE CLOSING_PAREN)?
    ;

dataTypeKeyword
    : BIGINT | INT | INTEGER | SMALLINT | TINYINT
    | FLOAT | REAL | DOUBLE | DECIMAL | NUMERIC | NUMBER
    | VARCHAR | NVARCHAR | CHAR | NCHAR | TEXT | STRING | CLOB | BLOB | BYTEA | BINARY | VARBINARY
    | BOOLEAN | BOOL
    | DATE | TIME | TIMESTAMP | TIMESTAMPTZ | DATETIME | INTERVAL
    | UUID | JSON | JSONB | XML
    ;

// 结构化列约束（NOT NULL / DEFAULT / CHECK / REFERENCES / AUTO_INCREMENT / IDENTITY / UNIQUE / PRIMARY KEY）
columnConstraint
    : (CONSTRAINT identifier)? (
        NOT NULL
      | NULL
      | PRIMARY KEY clusterKind?
      | UNIQUE clusterKind?
      | CHECK OPENING_PAREN expression CLOSING_PAREN
      | DEFAULT expression
      | REFERENCES table (OPENING_PAREN identifier CLOSING_PAREN)?
        (ON (DELETE | UPDATE) referentialAction)*
      | AUTO_INCREMENT
      // SQL Server IDENTITY[(seed, increment)] — 高价值常见语法
      | IDENTITY (OPENING_PAREN LONG_VALUE (COMMA LONG_VALUE)? CLOSING_PAREN)?
      | GENERATED (ALWAYS | BY DEFAULT) AS IDENTITY
      )
    ;

// SQL Server 索引聚集属性（PRIMARY KEY / UNIQUE 后可选）：CLUSTERED / NONCLUSTERED
clusterKind
    : NONCLUSTERED
    | CLUSTERED
    ;

// 列规格兜底透传（COMMENT '...' / MATERIALIZED expr / STORED / AS expr 等未结构化的方言选项）
// 表级选项同样使用此产生式，按上游 CreateParameter 透传为字符串
createParameter
    : COMMENT S_CHAR_LITERAL
    | AS expression
    | DEFAULT expression
    | CHECK OPENING_PAREN expression CLOSING_PAREN
    | MATERIALIZED expression
    | WITH OPENING_PAREN parameterListItem (COMMA parameterListItem)* CLOSING_PAREN   // 表级 WITH (fillfactor=70)，对齐上游
    | createParameterAtom (EQUALS? createParameterAtom)*    // ENGINE = InnoDB / CHARSET utf8 / AUTO_INCREMENT / UNSIGNED 等
    ;

// 括号内 key=value 列表（WITH / OPTIONS 参数），对齐上游 AList
parameterListItem
    : createParameterAtom (EQUALS createParameterAtom)?
    ;

createParameterAtom
    : identifier (OPENING_PAREN (parameterListItem (COMMA parameterListItem)*)? CLOSING_PAREN)?   // 支持 MergeTree() / OPTIONS (k = v) 等形式
    | LONG_VALUE | S_CHAR_LITERAL | MAX | TRUE | FALSE   // 布尔值（Spanner OPTIONS allow_commit_timestamp = true）
    | ON | OFF   // SQL Server 索引 WITH 选项 ONLINE = ON / PAD_INDEX = OFF（#2020）
    // 注意：PARTITION 已从本列表移除，表级 PARTITION BY 走 tablePartitionClause（#1668），避免原子吞掉后无法匹配分区定义列表
    | ORDER | BY | SAMPLE | HASH   // 表级选项保留关键字（ORDER BY / SAMPLE BY）
    ;

// Oracle ENABLE/DISABLE ROW MOVEMENT（ROW 为保留 token，MOVEMENT 走 identifier）
rowMovementClause
    : (ENABLE | DISABLE) ROW identifier
    ;

referentialAction
    : CASCADE | SET NULL | SET DEFAULT | RESTRICT | NO ACTION
    ;

tableConstraint
    : (CONSTRAINT identifier)? (
        PRIMARY KEY clusterKind? OPENING_PAREN identifierList CLOSING_PAREN usingIndexClause? indexOption*
      | UNIQUE clusterKind? OPENING_PAREN identifierList CLOSING_PAREN usingIndexClause? indexOption*
      | UNIQUE identifier? clusterKind? USING identifier? OPENING_PAREN indexColumnList CLOSING_PAREN indexOption*
      | UNIQUE identifier? clusterKind? OPENING_PAREN indexColumnList CLOSING_PAREN indexOption*
      | CHECK OPENING_PAREN expression CLOSING_PAREN
      | FOREIGN KEY OPENING_PAREN identifierList CLOSING_PAREN
        REFERENCES table (OPENING_PAREN identifierList CLOSING_PAREN)?
        (ON (DELETE | UPDATE) referentialAction)*
      | EXCLUDE WHERE OPENING_PAREN expression CLOSING_PAREN
      | (UNIQUE | FULLTEXT | SPATIAL)? (KEY | INDEX) identifier? OPENING_PAREN indexColumnList CLOSING_PAREN indexOption*
      | (KEY | INDEX) identifier? OPENING_PAREN indexColumnList CLOSING_PAREN indexOption*
      )
    ;

// MySQL 索引尾选项：USING BTREE/HASH、COMMENT '...'、KEY_BLOCK_SIZE n、VISIBLE/INVISIBLE 等
// USING/COMMENT 单独结构化；其余（KEY_BLOCK_SIZE/VISIBLE/INVISIBLE/AUTO_INCREMENT）走 identifier 兜底透传
indexOption
    : USING identifier
    | COMMENT S_CHAR_LITERAL
    | identifier (EQUALS? (identifier | LONG_VALUE | S_CHAR_LITERAL))?
    ;

// Spanner INTERLEAVE IN PARENT table [ON DELETE CASCADE|NO ACTION]
// PARENT 为非保留字，按上游走 identifier 匹配
spannerInterleaveIn
    : INTERLEAVE IN identifier? table (ON DELETE (CASCADE | NO ACTION))?
    ;

// Oracle/DB2: USING INDEX [index_name] [TABLESPACE ts]
// #2039：TABLESPACE 必须优先于 identifier?，否则 TABLESPACE 会被当成索引名（nonReservedKeyword）
usingIndexClause
    : USING INDEX TABLESPACE identifier
    | USING INDEX identifier TABLESPACE identifier
    | USING INDEX identifier?
    ;

// MySQL 索引列：col [(prefix_len)] [ASC|DESC] 或 (表达式) [ASC|DESC]（功能性索引）
// prefix_len 对齐 MySQL KEY idx (name(10)) 前缀索引
indexColumnList
    : indexColumn (COMMA indexColumn)*
    ;

indexColumn
    : (identifier (OPENING_PAREN LONG_VALUE CLOSING_PAREN)? | OPENING_PAREN expression CLOSING_PAREN) (ASC | DESC)?
    ;

likeOption
    : (INCLUDING | EXCLUDING) (DEFAULTS | CONSTRAINTS | INDEXES | COMMENTS | IDENTITY | ALL)
    ;

// ══════════════════════════════════════════════
// CREATE VIEW
// ══════════════════════════════════════════════

createView
    : CREATE (OR REPLACE)? (FORCE | NO FORCE)? (TEMPORARY | TEMP)? RECURSIVE? SECURE? VIEW (IF NOT EXISTS)? table
      (OPENING_PAREN identifierList CLOSING_PAREN)?
      AS selectStatement
      (WITH (CASCADED | LOCAL)? CHECK OPTION)?
      (WITH READ ONLY)?
    ;

// ══════════════════════════════════════════════
// CREATE INDEX
// ══════════════════════════════════════════════

createIndex
    : CREATE UNIQUE? INDEX (IF NOT EXISTS)? identifier ON table
      (USING identifier)?   // PostgreSQL 索引方法：USING btree | gist | gin | ...
      OPENING_PAREN orderByItem (COMMA orderByItem)* CLOSING_PAREN
      (INCLUDE OPENING_PAREN columnList CLOSING_PAREN)?   // #2462 SQL Server INCLUDE 覆盖列
      whereClause?
      // #2020 SQL Server 索引 WITH 选项：WITH (PAD_INDEX = OFF, FILLFACTOR = 80, ...)
      (WITH OPENING_PAREN parameterListItem (COMMA parameterListItem)* CLOSING_PAREN)?
    ;

// ══════════════════════════════════════════════
// ALTER TABLE
// ══════════════════════════════════════════════

alterStatement
    : ALTER TABLE table alterOperation (COMMA alterOperation)*
    ;

// RENAME [TABLE] [IF EXISTS] old TO new [, old TO new]* [WAIT n | NOWAIT]
renameTableStatement
    : RENAME TABLE? IF? EXISTS? table (WAIT LONG_VALUE | NOWAIT)? TO table
      (COMMA table TO table)*
    ;

// ANALYZE 语句
analyzeStatement
    : ANALYZE table
    ;

// COMMENT ON <目标> IS '文本' | IS NULL（#2562 NULL=删除注释）
// TABLE/COLUMN/VIEW 结构化；#2639 其余 PG 目标（SCHEMA/DATABASE/ROLE/TYPE/DOMAIN/FUNCTION/...）透传
commentStatement
    : COMMENT ON (TABLE table | COLUMN columnRef | VIEW table) IS commentText
    | COMMENT ON commentOnTarget IS commentText
    ;

commentText
    : S_CHAR_LITERAL
    | NULL
    ;

commentOnTarget
    : ~(IS | SEMICOLON | EOF)+
    ;

// EXECUTE / EXEC / CALL proc(args) 或无括号形式 EXEC proc arg1, @out OUTPUT（#268）
// 空括号 CALL p() 必须允许（回归：StatementsBatch4Test.Execute_CallNoArgs）
executeStatement
    : (EXEC | EXECUTE | CALL) table
      ( OPENING_PAREN (executeArg (COMMA executeArg)*)? CLOSING_PAREN
      | executeArg (COMMA executeArg)*
      )?
    ;

executeArg
    : (SINGLE_AT_IDENTIFIER | S_AT_IDENTIFIER | identifier) (EQUALS | ASSIGN) expression OUTPUT?
    | expression OUTPUT?
    ;

// PURGE 语句（Oracle）
purgeStatement
    : PURGE (
        TABLE table
      | INDEX table DOT identifier
      | RECYCLEBIN
      | DBA_RECYCLEBIN
      | TABLESPACE identifier (USER identifier)?
    )
    ;

// ALTER VIEW / REPLACE VIEW v [(cols)] AS SELECT ...
alterViewStatement
    : (ALTER | REPLACE) VIEW table (OPENING_PAREN identifierList CLOSING_PAREN)? AS selectStatement
    ;

// ALTER SESSION operation params（Oracle）
alterSessionStatement
    : ALTER SESSION (SET identifier (EQUALS expression)? (COMMA identifier (EQUALS expression)?)*
                    | identifier (identifier)*)
    ;

// ALTER SYSTEM operation params（Oracle）
alterSystemStatement
    : ALTER SYSTEM (SET identifier (EQUALS expression)? (COMMA identifier (EQUALS expression)?)*
                    | identifier (identifier)*)
    ;

// ALTER SEQUENCE name [选项...]
alterSequenceStatement
    : ALTER SEQUENCE sequence=table alterSequenceOption*
    ;

alterSequenceOption
    : RESTART (WITH LONG_VALUE)?
    | INCREMENT BY LONG_VALUE
    | MINVALUE LONG_VALUE
    | NOMINVALUE
    | MAXVALUE LONG_VALUE
    | NOMAXVALUE
    | CACHE LONG_VALUE
    | NOCACHE
    | CYCLE
    | NOCYCLE
    | ORDER
    | NOORDER
    ;

// CREATE [OR REPLACE] [PUBLIC] SYNONYM name FOR target
createSynonymStatement
    : CREATE (OR REPLACE)? PUBLIC? SYNONYM identifier (FOR identifier (DOT identifier)?)?
    ;

// BEGIN ... END 块（PL/SQL / T-SQL）
blockStatement
    : BEGIN statement (SEMICOLON statement)* SEMICOLON? END
    ;

// DECLARE var [= expr] [, var2 [= expr2]]
declareStatement
    : DECLARE declareItem (COMMA declareItem)*
    ;

declareItem
    : (identifier | SINGLE_AT_IDENTIFIER | S_AT_IDENTIFIER) dataType (EQUALS expression)?
    ;

// IF condition statement [ELSE statement]
ifElseStatement
    : IF expression statement (ELSE statement)?
    ;

// CREATE [OR REPLACE|OR ALTER] FUNCTION|PROCEDURE name ... ;（body 作为 token 流保留）
// OR ALTER 对齐 SQL Server #1978
createFunctionStatement
    : CREATE (OR (REPLACE | ALTER))? (FUNCTION | PROCEDURE) table functionBodyTokens
    ;

// 函数/过程体：简化为收集到分号前的所有 token 文本（对齐上游 captureFunctionBody 的容器式行为）
functionBodyTokens
    : ~(SEMICOLON)+
    ;

alterOperation
    // #2112 MODIFY [COLUMN] [IF EXISTS] col type...
    : MODIFY COLUMN? (IF EXISTS)? columnDefinition
    // #599 MODIFY [COLUMN] [IF EXISTS] col NULL | NOT NULL（仅改可空性，无类型）
    | MODIFY COLUMN? (IF EXISTS)? identifier (NOT NULL | NULL)
    | CHANGE COLUMN? identifier columnDefinition
    // #1875 ADD [COLUMN] [IF NOT EXISTS] col type...
    | ADD COLUMN? (IF NOT EXISTS)? columnDefinition
    // SQL Server：ADD CONSTRAINT name DEFAULT expr FOR col
    | ADD CONSTRAINT identifier DEFAULT expression FOR identifier
    | ADD tableConstraint
    // #2112 DROP [COLUMN] [IF EXISTS] col
    | DROP COLUMN? (IF EXISTS)? identifier
    | DROP PRIMARY KEY
    | DROP UNIQUE (identifier | OPENING_PAREN identifierList CLOSING_PAREN)
    | DROP FOREIGN KEY identifier
    | DROP CONSTRAINT identifier
    | ALTER COLUMN? identifier (SET DEFAULT expression | DROP DEFAULT | SET NOT NULL | DROP NOT NULL | TYPE dataType | SET DATA TYPE dataType | SET VISIBLE | SET INVISIBLE)
    | RENAME COLUMN? identifier TO identifier
    | RENAME TO identifier
    | RENAME INDEX identifier TO identifier
    | RENAME KEY identifier TO identifier
    | RENAME CONSTRAINT identifier TO identifier
    | (ENABLE | DISABLE | FORCE) ROW LEVEL SECURITY
    | NO FORCE ROW LEVEL SECURITY
    | ENGINE EQUALS? identifier
    | COMMENT EQUALS? S_CHAR_LITERAL
    | CONVERT TO CHARACTER SET identifier (COLLATE EQUALS? identifier)?
    | DEFAULT CHARACTER SET identifier (COLLATE EQUALS? identifier)?
    | CHARACTER SET identifier (COLLATE EQUALS? identifier)?
    // #1668：ADD PARTITION 支持多个 partitionDef
    | ADD PARTITION OPENING_PAREN partitionDef (COMMA partitionDef)* CLOSING_PAREN
    | ADD PARTITION partitionDef
    | DROP PARTITION identifierList
    | TRUNCATE PARTITION identifierList
    | COALESCE PARTITION LONG_VALUE
    | REORGANIZE PARTITION identifierList INTO OPENING_PAREN partitionDef (COMMA partitionDef)* CLOSING_PAREN
    | EXCHANGE PARTITION identifier WITH TABLE table
    | REMOVE PARTITIONING
    | PARTITION BY identifier
    ;

partitionDef
    : PARTITION? partitionName=identifier VALUES? (LESS THAN OPENING_PAREN expression CLOSING_PAREN | IN OPENING_PAREN expressionList CLOSING_PAREN)?
    ;

// ══════════════════════════════════════════════
// DROP TABLE / VIEW / INDEX
// ══════════════════════════════════════════════

dropStatement
    : DROP (TABLE | VIEW) (IF EXISTS)? table (COMMA table)* (CASCADE | RESTRICT)?
    | DROP INDEX (IF EXISTS)? table (ON table)? (CASCADE | RESTRICT)?
    // DROP FUNCTION/PROCEDURE [IF EXISTS] [schema.]name[(args)] — #1994 批解析前置
    | DROP (FUNCTION | PROCEDURE) (IF EXISTS)? table
      (OPENING_PAREN (dataType (COMMA dataType)*)? CLOSING_PAREN)?
      (CASCADE | RESTRICT)?
    ;

// ══════════════════════════════════════════════
// TRUNCATE
// ══════════════════════════════════════════════

truncateStatement
    : TRUNCATE TABLE? table (CASCADE | RESTRICT)?
    ;

// ══════════════════════════════════════════════
// Transaction control
// ══════════════════════════════════════════════

commitStatement
    : COMMIT
    ;

rollbackStatement
    : ROLLBACK WORK? (TO SAVEPOINT? identifier)?
    ;

savepointStatement
    : SAVEPOINT identifier
    ;

// ══════════════════════════════════════════════
// USE / SET / SHOW / DESCRIBE / EXPLAIN / GRANT
// ══════════════════════════════════════════════

useStatement
    : USE identifier
    ;

setStatement
    : SET (SESSION | LOCAL)? (identifier | S_AT_IDENTIFIER | SINGLE_AT_IDENTIFIER) (EQUALS | TO) expression
    | SET identifier table (ON | OFF)   // #2605 SQL Server SET IDENTITY_INSERT t ON|OFF（IDENTITY_INSERT 无专用 token，visitor 语义校验配对）
    | SET (SESSION | LOCAL)? (identifier | S_AT_IDENTIFIER | SINGLE_AT_IDENTIFIER) (ON | OFF)   // #2604 SET NOCOUNT ON 等布尔开关
    ;

// RESET 语句：RESET name | RESET ALL
// 注意：TIME ZONE 形式因 TIME 是关键字而非 identifier，暂不支持（需单独处理）
resetStatement
    : RESET (identifier | ALL)
    ;

showStatement
    : SHOW (FULL? COLUMNS FROM table (LIKE expression | WHERE expression)?)
    | SHOW (INDEX | INDEXES) FROM table
    | SHOW TABLES (FROM identifier)? (LIKE expression | WHERE expression)?
    | SHOW identifier
    | SHOW identifier identifier
    ;

describeStatement
    : (DESCRIBE | DESC) table
    ;

explainStatement
    : (EXPLAIN | ANALYZE) (ANALYZE | VERBOSE)* explainOptionList? statement
    ;

// PostgreSQL EXPLAIN 括号选项列表：(ANALYZE, VERBOSE, COSTS, BUFFERS) / (FORMAT JSON) / (SUMMARY) 等
explainOptionList
    : OPENING_PAREN explainOption (COMMA explainOption)* CLOSING_PAREN
    ;

explainOption
    : (ANALYZE | VERBOSE | COSTS | BUFFERS | TIMING | SUMMARY | SETTINGS | WAL)
      (TRUE | FALSE | ON | OFF | LONG_VALUE)?
    | FORMAT (TEXT | XML | JSON | YAML)
    ;

grantStatement
    : GRANT privilegeList ON table TO grantee (WITH GRANT OPTION)?
    ;

privilegeList
    : ALL PRIVILEGES?
    | privilegeName (OPENING_PAREN identifierList CLOSING_PAREN)? (COMMA privilegeName (OPENING_PAREN identifierList CLOSING_PAREN)?)*
    ;

privilegeName
    : identifier
    | SELECT | INSERT | UPDATE | DELETE | EXECUTE | CREATE | DROP | ALTER | REFERENCES | USE
    ;

grantee
    : identifier
    | PUBLIC
    ;

// ══════════════════════════════════════════════
// SESSION statement (JSqlParser 5.4)
// ══════════════════════════════════════════════

sessionStatement
    : SESSION (START | APPLY | DROP | SHOW | DESCRIBE) identifier? (WITH sessionOption (COMMA sessionOption)*)?
    ;

sessionOption
    : identifier EQUALS sessionOptionValue
    ;

// SESSION option 值侧：接受标识符、布尔/开关关键字、数字、字符串
// 对齐上游 commit 6c98f10f（值侧支持 true/false/on/off/yes/no 等）
sessionOptionValue
    : identifier
    | TRUE | FALSE | ON | OFF | NO
    | LONG_VALUE
    | S_CHAR_LITERAL
    ;

// ══════════════════════════════════════════════
// LOCK TABLE statement
// ══════════════════════════════════════════════

lockStatement
    : LOCK TABLE table IN lockMode MODE (NOWAIT | WAIT LONG_VALUE)?
    ;

lockMode
    : ROW SHARE
    | ROW EXCLUSIVE
    | SHARE ROW EXCLUSIVE
    | SHARE UPDATE
    | SHARE
    | EXCLUSIVE
    ;

// ══════════════════════════════════════════════
// CREATE POLICY statement (PostgreSQL RLS)
// ══════════════════════════════════════════════

createPolicy
    : CREATE POLICY identifier ON table
      (FOR (ALL | SELECT | INSERT | UPDATE | DELETE))?
      (TO identifier (COMMA identifier)*)?
      (USING OPENING_PAREN expression CLOSING_PAREN)?
      (WITH CHECK OPENING_PAREN expression CLOSING_PAREN)?
    ;

// ══════════════════════════════════════════════
// CREATE SEQUENCE statement
// ══════════════════════════════════════════════

createSequence
    : CREATE SEQUENCE table sequenceParameter*
    ;

sequenceParameter
    : INCREMENT BY LONG_VALUE
    | INCREMENT LONG_VALUE
    | START WITH LONG_VALUE
    | START LONG_VALUE
    | RESTART (WITH LONG_VALUE)?
    | MAXVALUE LONG_VALUE
    | NOMAXVALUE
    | MINVALUE LONG_VALUE
    | NOMINVALUE
    | CYCLE
    | NOCYCLE
    | CACHE LONG_VALUE
    | NOCACHE
    | ORDER
    | NOORDER
    | KEEP
    | NOKEEP
    ;

// CREATE SCHEMA [IF NOT EXISTS] [catalog.]schemaName [AUTHORIZATION auth] — commit ac46c434
createSchema
    : CREATE SCHEMA (IF NOT EXISTS)? schemaQualifiedName (AUTHORIZATION identifier)?
    ;

// catalog.schema 形式的限定名
schemaQualifiedName
    : identifier (DOT identifier)?
    ;

// #2070 CREATE DATABASE [IF NOT EXISTS] name
createDatabaseStatement
    : CREATE DATABASE (IF NOT EXISTS)? identifier
    ;

// ══════════════════════════════════════════════
// RETURNING clause
// ══════════════════════════════════════════════

returningClause
    : (RETURNING | RETURN)
      (WITH OPENING_PAREN returningOutputAlias (COMMA returningOutputAlias)* CLOSING_PAREN)?
      selectColumnList
      (INTO table (COMMA table)*)?
    ;

returningOutputAlias
    : identifier AS identifier
    ;

// ══════════════════════════════════════════════
// EXPRESSIONS
// ══════════════════════════════════════════════

expression
    : ternaryExpr
    ;

// #2436/#2466 ClickHouse 三元条件 cond ? then : else（右结合；else 分支嵌套吸收）
// 注意：else 分隔 ':' 紧跟标识符（如 ':c'）会被 lexer 合成命名参数 token，需写 ': c'
ternaryExpr
    : orExpression (QUESTION_MARK ternaryExpr COLON ternaryExpr)?
    ;

orExpression
    : andExpression (OR andExpression)*
    ;

andExpression
    : notExpression (AND notExpression)*
    ;

notExpression
    : NOT notExpression
    | predicate
    ;

predicate
    : NOT? EXISTS OPENING_PAREN selectStatement CLOSING_PAREN
    | concatenationExpr predicateSuffix?
    ;

predicateSuffix
    : comparisonOperator concatenationExpr
    // ANY/ALL/SOME 支持 PostgreSQL 数组/参数表达式，也保留子查询形式
    | comparisonOperator (ANY | SOME | ALL) OPENING_PAREN (selectStatement | concatenationExpr) CLOSING_PAREN
    | (NOT? IN | GLOBAL NOT? IN) OPENING_PAREN (selectStatement | expressionList) CLOSING_PAREN
    | NOT? BETWEEN (SYMMETRIC | ASYMMETRIC)? concatenationExpr AND concatenationExpr
    | NOT? (LIKE | ILIKE | RLIKE | REGEXP | REGEXP_LIKE | MATCH_ANY | MATCH_ALL | MATCH_PHRASE | MATCH_PHRASE_PREFIX | MATCH_REGEXP) BINARY? (ANY | ALL)? concatenationExpr (ESCAPE concatenationExpr)?
    | NOT? SIMILAR TO concatenationExpr (ESCAPE concatenationExpr)?
    | IS NOT? (NULL | TRUE | FALSE | UNKNOWN)
    | IS NOT? DISTINCT FROM concatenationExpr
    | ISNULL
    | NOTNULL
    | NOT? MEMBER OF concatenationExpr
    | OVERLAPS concatenationExpr
    | EXCLUDES OPENING_PAREN expressionList CLOSING_PAREN
    | INCLUDES OPENING_PAREN expressionList CLOSING_PAREN
    ;

concatenationExpr
    : additiveExpr ((CONCAT | PIPE) additiveExpr)* (COLLATE (S_CHAR_LITERAL | identifier))?
    ;

additiveExpr
    : multiplicativeExpr ((PLUS | MINUS) multiplicativeExpr)*
    ;

multiplicativeExpr
    : unaryExpr ((MULTIPLY | DIVIDE | MODULO | DIV) unaryExpr)*
    ;

unaryExpr
    : (PLUS | MINUS) unaryExpr
    | postfixExpr
    ;

postfixExpr
    : primaryExpr
      ( DOT identifier
      | DOT LONG_VALUE    // #2454 ClickHouse tuple 位置访问 t.1（列名直接存数字原文）
      | OPENING_PAREN (DISTINCT? expressionList | MULTIPLY)? CLOSING_PAREN
        withinGroupClause? filterClause? overClause?
      | AT TIME ZONE expression
      | DOUBLE_COLON colDataType
      | LBRACKET expression (COLON expression)? RBRACKET
      | LBRACKET COLON expression RBRACKET
      )*
    ;

primaryExpr
    : literal
    | parameter
    | caseExpr
    | castExpr
    | extractExpr
    | intervalExpr
    | odbcEscapeExpr
    | xmlParseExpr
    | xmlSerializeExpr
    | trimFunction
    | functionExpr
    | subSelect
    | structType
    | lambdaExpression
    | connectByPriorOperator
    | connectByRootOperator
    | keyExpression
    | fullTextSearch
    | namedFunctionParameter
    | arrayConstructor
    | rowConstructor
    | timeKeyExpression
    | OPENING_PAREN expression CLOSING_PAREN
    | columnRef
    | MULTIPLY
    ;

// 时间关键字表达式：CURRENT_DATE / CURRENT_TIME / CURRENT_TIMESTAMP / CURRENT_TIMEZONE
// LOCALTIME / LOCALTIMESTAMP（可选空括号 ()），与上游 TimeKeyExpression 对齐
timeKeyExpression
    : (CURRENT_DATE | CURRENT_TIME | CURRENT_TIMESTAMP | CURRENT_TIMEZONE | LOCALTIME | LOCALTIMESTAMP)
      (OPENING_PAREN CLOSING_PAREN)?
    ;

// PostgreSQL 数组构造器：ARRAY[1, 2, 3]
// 注意：纯 [...] 形式与 SQL Server 的 QUOTED_IDENTIFIER 冲突，仅支持 ARRAY 关键字形式
arrayConstructor
    : ARRAY LBRACKET arrayElementList? RBRACKET
    ;

arrayElementList
    : arrayElement (COMMA arrayElement)*
    ;

arrayElement
    : expression (COLON expression)?
    ;

// 行构造器：ROW(1, 2, 3)
rowConstructor
    : ROW OPENING_PAREN expressionList CLOSING_PAREN
    ;

// TRIM([LEADING|TRAILING|BOTH] [chars] [FROM] str)
trimFunction
    : TRIM OPENING_PAREN (LEADING | TRAILING | BOTH)? expression?
      (FROM | COMMA) expression CLOSING_PAREN
    | TRIM OPENING_PAREN expression CLOSING_PAREN
    ;

// Oracle/PostgreSQL 命名函数参数（仅在函数参数位置有意义，但作为 primaryExpr 备选以便复用）
// 对应上游 commit 834afe18 / OracleNamedFunctionParameter + PostgresNamedFunctionParameter
namedFunctionParameter
    : identifier ARROW expression
    | identifier ASSIGN expression
    ;

keyExpression
    : KEY columnRef
    ;

fullTextSearch
    : MATCH OPENING_PAREN columnRef (COMMA columnRef)* CLOSING_PAREN
      AGAINST OPENING_PAREN expression (searchModifier)? CLOSING_PAREN
    ;

searchModifier
    : IN NATURAL LANGUAGE MODE (WITH QUERY EXPANSION)?
    | IN BOOLEAN MODE
    | WITH QUERY EXPANSION
    ;

literal
    : LONG_VALUE
    | S_DOUBLE
    | S_CHAR_LITERAL
    | S_ORACLE_Q_STRING
    | S_DOLLAR_QUOTED_STRING
    | S_HEX
    | NULL
    | TRUE
    | FALSE
    | dateTimeLiteral
    ;

// 日期时间类型前缀字面量：DATE '2024-01-01'、TIMESTAMP '2024-01-01 10:00:00' 等
dateTimeLiteral
    : (DATE | DATETIME | TIME | TIMESTAMP | TIMESTAMPTZ) (S_CHAR_LITERAL | QUOTED_IDENTIFIER)
    ;

parameter
    : S_PARAMETER
    | QUESTION_MARK
    | S_AT_IDENTIFIER
    | SINGLE_AT_IDENTIFIER
    | S_JDBC_NAMED_PARAM
    | COLON LONG_VALUE
    ;

lambdaExpression
    : (identifier | OPENING_PAREN identifierList CLOSING_PAREN) LAMBDA_ARROW expression
    ;

structType
    : STRUCT MINOR_THAN structParameters GREATER_THAN OPENING_PAREN selectColumnList CLOSING_PAREN
    | STRUCT OPENING_PAREN selectColumnList CLOSING_PAREN
    | LBRACE structArgument (COMMA structArgument)* RBRACE (DOUBLE_COLON STRUCT OPENING_PAREN structParameters CLOSING_PAREN)?
    ;

structParameters
    : structParameter (COMMA structParameter)*
    ;

structParameter
    : identifier? dataType
    ;

structArgument
    : (identifier | S_CHAR_LITERAL) DOUBLE_COLON expression
    ;

connectByPriorOperator
    : PRIOR expression
    ;

// Oracle CONNECT_BY_ROOT expression（commit 624a768b）
connectByRootOperator
    : CONNECT_BY_ROOT expression
    ;

caseExpr
    : CASE (expression)? whenExpr+ (ELSE expression)? END
    ;

whenExpr
    : WHEN expression THEN expression
    ;

castExpr
    : (CAST | TRY_CAST | SAFE_CAST) OPENING_PAREN expression AS dataType castCharacterSetClause? (FORMAT S_CHAR_LITERAL)? CLOSING_PAREN
    ;

// MySQL CAST 目标类型后的字符集子句：CHARACTER SET utf8mb4 [COLLATE x]，对齐 #2298
castCharacterSetClause
    : CHARACTER SET identifier (COLLATE identifier)?
    ;

// #1139 ODBC 转义：{fn timestampadd(...)} / {d '2020-01-01'} / {t '12:00:00'} / {ts '...'}
odbcEscapeExpr
    : LBRACE identifier identifier OPENING_PAREN expressionList? CLOSING_PAREN RBRACE   // {fn name(...)}
    | LBRACE identifier S_CHAR_LITERAL RBRACE                                            // {d '...'} / {t '...'} / {ts '...'}
    ;

// #2146 / #1564 Oracle XML 函数：用固定关键字避免与普通 functionExpr 冲突
xmlParseExpr
    : XMLPARSE OPENING_PAREN (CONTENT | DOCUMENT) expression identifier? CLOSING_PAREN
    ;

xmlSerializeExpr
    : XMLSERIALIZE OPENING_PAREN (CONTENT | DOCUMENT) expression AS dataType CLOSING_PAREN
    ;

extractExpr
    // #673 Oracle：EXTRACT(DAY FROM expr DAY TO SECOND)
    : EXTRACT OPENING_PAREN extractField FROM expression (intervalUnit (TO intervalUnit)?)? CLOSING_PAREN
    ;

extractField
    : identifier
    | YEAR | MONTH | DAY | HOUR | MINUTE | SECOND
    ;

// #673 INTERVAL '1' DAY TO SECOND / INTERVAL expr HOUR TO MINUTE
intervalExpr
    : INTERVAL expression intervalUnit (TO intervalUnit)?
    | INTERVAL expression
    ;

intervalUnit
    : (YEAR | MONTH | DAY | HOUR | MINUTE | SECOND) (OPENING_PAREN LONG_VALUE CLOSING_PAREN)?
    ;

functionExpr
    : transcodingFunction
    | jsonObjectFunction
    | jsonArrayFunction
    | jsonValueFunction
    | jsonExistsFunction
    | jsonQueryFunction
    | jsonObjectAggFunction
    | jsonArrayAggFunction
    | specialStringFunction          // SQL 标准 SUBSTRING(x FROM 1 FOR 3) / POSITION(a IN b) / OVERLAY(x PLACING y FROM 1)
    | assertFunction                 // #2642 BigQuery ASSERT(cond [, 'msg'])
    | identifier OPENING_PAREN (DISTINCT? expressionList | MULTIPLY)? CLOSING_PAREN
      functionKeywordArgument*
      keepExpression?
      withinGroupClause? filterClause? overClause?
    | groupConcatFunction
    | NEXTVAL OPENING_PAREN expressionList CLOSING_PAREN
    | NEXTVAL FOR columnRef
    | NEXT VALUE FOR columnRef
    ;

// #2642 BigQuery ASSERT 函数形式：ASSERT(cond, 'msg')
assertFunction
    : ASSERT OPENING_PAREN (DISTINCT? expressionList | MULTIPLY)? CLOSING_PAREN
      functionKeywordArgument*
      keepExpression?
      withinGroupClause? filterClause? overClause?
    ;

// SQL 标准命名参数字符串函数：SUBSTRING/SUBSTR/POSITION/OVERLAY
// 语法：name(expr [FROM|IN|PLACING] expr [FOR|FROM expr [FOR expr]])
specialStringFunction
    : identifier OPENING_PAREN expression (FROM | IN | PLACING) namedFunctionParamTail CLOSING_PAREN
    ;

namedFunctionParamTail
    : expression ((FROM | FOR) expression (FOR expression)?)?
    ;

// CONVERT / TRY_CONVERT / SAFE_CONVERT 双风格转码函数
//   - 转码风格：CONVERT(expr USING transcodingName)
//   - 类型转换风格：CONVERT(dataType, expr[, style])
transcodingFunction
    : (TRY_CONVERT | SAFE_CONVERT | CONVERT) OPENING_PAREN transcodingBody CLOSING_PAREN
    ;

transcodingBody
    : dataType COMMA expression (COMMA LONG_VALUE)?   #transcodingTypeStyle
    | expression USING transcodingName                 #transcodingTranscodeStyle
    ;

transcodingName
    : identifier (DOT identifier)*
    ;

// JSON_OBJECT 标量函数
jsonObjectFunction
    : JSON_OBJECT OPENING_PAREN
      (jsonKeyValuePair (COMMA jsonKeyValuePair)*)?
      (onNullClause)?
      (STRICT)?
      (uniqueKeysClause)?
      (jsonReturningClause)?
      CLOSING_PAREN
    ;

jsonKeyValuePair
    : (KEY)? (S_CHAR_LITERAL | columnRef)
      ((VALUE | DOUBLE_COLON | COLON | COMMA) (S_CHAR_LITERAL | columnRef | expression))?
      (FORMAT JSON (ENCODING identifier)?)?
    // 无空格冒号形式 key:bar —— :bar 被 S_JDBC_NAMED_PARAM 吞掉（lexer 最大匹配），
    // 此分支把命名参数整体当作冒号分隔符 + 值，由 visitor 拆解前导冒号
    | (KEY)? (S_CHAR_LITERAL | columnRef) S_JDBC_NAMED_PARAM (FORMAT JSON (ENCODING identifier)?)?
    ;

// JSON_ARRAY 标量函数
jsonArrayFunction
    : JSON_ARRAY OPENING_PAREN
      (jsonArrayElement (COMMA jsonArrayElement)*)?
      (onNullClause)?
      (jsonReturningClause)?
      CLOSING_PAREN
    ;

jsonArrayElement
    : expression (FORMAT JSON (ENCODING identifier)?)?
    ;

onNullClause
    : (NULL | ABSENT) ON NULL
    ;

uniqueKeysClause
    : (WITH | WITHOUT) UNIQUE KEYS
    ;

jsonReturningClause
    : RETURNING dataType (FORMAT JSON (ENCODING identifier)?)?
    ;

// JSON_VALUE(input, path [PASSING ...] [RETURNING ...] [ON EMPTY ...] [ON ERROR ...])
jsonValueFunction
    : JSON_VALUE OPENING_PAREN
      jsonFunctionInput COMMA expression
      (PASSING expression (COMMA expression)*)?
      (jsonReturningClause)?
      (jsonValueBehavior ON EMPTY_KW)?
      (jsonValueBehavior ON ERROR)?
      CLOSING_PAREN
    ;

// JSON_EXISTS(input, path [PASSING ...] [ON ERROR ...])
jsonExistsFunction
    : JSON_EXISTS OPENING_PAREN
      jsonFunctionInput COMMA expression
      (PASSING expression (COMMA expression)*)?
      (jsonExistsBehavior ON ERROR)?
      CLOSING_PAREN
    ;

jsonFunctionInput
    : expression (FORMAT JSON (ENCODING identifier)?)?
    ;

// JSON_QUERY(input, path [PASSING ...] [RETURNING ...] [WRAPPER ...] [QUOTES ...] [ON EMPTY ...] [ON ERROR ...])
jsonQueryFunction
    : JSON_QUERY OPENING_PAREN
      jsonFunctionInput COMMA expression
      (PASSING expression (COMMA expression)*)?
      (jsonReturningClause)?
      (jsonWrapperClause)?
      (jsonQuotesClause)?
      (jsonQueryBehavior ON EMPTY_KW)?
      (jsonQueryBehavior ON ERROR)?
      (COMMA expression)*
      CLOSING_PAREN
    ;

// WRAPPER 子句：WITHOUT [ARRAY] WRAPPER | WITH [CONDITIONAL|UNCONDITIONAL] [ARRAY] WRAPPER
jsonWrapperClause
    : WITHOUT ARRAY? WRAPPER
    | WITH (CONDITIONAL | UNCONDITIONAL)? ARRAY? WRAPPER
    ;

// QUOTES 子句：(KEEP | OMIT) QUOTES [ON SCALAR STRING]
jsonQuotesClause
    : (KEEP | OMIT) QUOTES (ON SCALAR STRING)?
    ;

// JSON_QUERY 的 ON EMPTY / ON ERROR 行为（比 VALUE 多 TRUE/FALSE/EMPTY ARRAY/EMPTY OBJECT）
jsonQueryBehavior
    : ERROR
    | NULL
    | TRUE
    | FALSE
    | EMPTY_KW ARRAY?
    | EMPTY_KW OBJECT
    | DEFAULT expression
    ;

// JSON_OBJECTAGG([KEY] key (VALUE | : | ,) value [FORMAT JSON] [NULL|ABSENT ON NULL] [WITH|WITHOUT UNIQUE KEYS])
jsonObjectAggFunction
    : JSON_OBJECTAGG OPENING_PAREN
      (KEY)? (S_CHAR_LITERAL | columnRef)
      (VALUE | DOUBLE_COLON | COLON | COMMA)
      expression
      (FORMAT JSON)?
      (onNullClause)?
      (uniqueKeysClause)?
      CLOSING_PAREN
    ;

// JSON_ARRAYAGG(expr [FORMAT JSON] [ORDER BY ...] [NULL|ABSENT ON NULL])
jsonArrayAggFunction
    : JSON_ARRAYAGG OPENING_PAREN
      expression
      (FORMAT JSON)?
      (orderByClause)?
      (onNullClause)?
      CLOSING_PAREN
    ;

// JSON_VALUE 的 ON EMPTY / ON ERROR 行为：ERROR | NULL | DEFAULT expr | EMPTY
jsonValueBehavior
    : ERROR
    | NULL
    | EMPTY_KW
    | DEFAULT expression
    ;

// JSON_EXISTS 的 ON ERROR 行为：TRUE | FALSE | UNKNOWN | ERROR
jsonExistsBehavior
    : TRUE
    | FALSE
    | UNKNOWN
    | ERROR
    ;

// Oracle KEEP (DENSE_RANK FIRST|LAST ORDER BY ...)
keepExpression
    : KEEP OPENING_PAREN identifier (FIRST | LAST) orderByClause CLOSING_PAREN
    ;

// 通用函数关键字参数（在函数调用的 ) 之后附加）
// 对应上游 cd71aada / Function.KeywordArgument
// 例如：foo(arg1) SEPARATOR ',' 或 BigQuery 风格的关键字参数
functionKeywordArgument
    : nonReservedKeyword expression
    ;

// MySQL GROUP_CONCAT 函数（对应上游 commit ff28f826）
groupConcatFunction
    : GROUP_CONCAT OPENING_PAREN DISTINCT?
      (expressionList orderByClause? | orderByClause)?
      (SEPARATOR expression)?
      CLOSING_PAREN
      filterClause? overClause?
    ;

withinGroupClause
    : WITHIN GROUP OPENING_PAREN orderByClause CLOSING_PAREN
    ;

filterClause
    : FILTER OPENING_PAREN whereClause CLOSING_PAREN
    ;

overClause
    : OVER (identifier | windowSpecification)
    ;

expressionList
    : expression (COMMA expression)*
    ;

identifierList
    : identifier (COMMA identifier)*
    ;

columnRef
    : identifier (DOT identifier)* (oracleOuterJoinSuffix)?
    ;

// Oracle 老式外连接语法：column(+) — commit 834afe18
oracleOuterJoinSuffix
    : OPENING_PAREN PLUS CLOSING_PAREN
    ;

comparisonOperator
    : EQUALS
    | NOT_EQUALS
    | NOT_EQUALS2
    | NOT_EQUALS3
    | GREATER_THAN
    | MINOR_THAN
    | GREATER_THAN_EQUALS
    | MINOR_THAN_EQUALS
    | GEOMETRY_DISTANCE
    | GEOMETRY_DISTANCE_HASH
    | TILDE
    | TILDE_STAR
    | NOT_TILDE
    | NOT_TILDE_STAR
    | AT_AT
    | AT_AT_AT
    ;

// ══════════════════════════════════════════════
// Schema objects
// ══════════════════════════════════════════════

table
    : identifier (DOT identifier)*
    // SQL Server / T-SQL 表变量：@table_variable / @@spid 等，整段作为表名
    | SINGLE_AT_IDENTIFIER
    | S_AT_IDENTIFIER
    ;

alias
    : AS? identifier
    ;

identifier
    : IDENTIFIER
    | QUOTED_IDENTIFIER
    | nonReservedKeyword
    ;

nonReservedKeyword
    : ACTION | ACTIVE | ABSENT | ADD | AGGREGATE | ALTER | ALWAYS | ANALYZE | APPLY | ASSERT | ATTACH
    | AT | AUTHORIZATION | AUTO | AUTO_INCREMENT
    | BEFORE | BEGIN | BIT | BOTH | BULK | BUFFERS
    | CACHE | CALL | CASCADE | CARET | CERTIFICATE | CHANGE | CHECKPOINT | CLOSE
    | COALESCE | COLLATE | COLUMN | COLUMNS | COMMIT | COMMENT | COMPLETION | CONNECTION | CONTENT | COPY
    | CONFLICT | CONSTRAINTS | CONVERT | COSTS | COUNT | CREATED | CURRENT_DATE | CURRENT_TIME | CURRENT_TIMESTAMP | CURRENT_TIMEZONE | CYCLE
    | DATABASE | DATA | DECLARE | DEFAULTS | DEFINE | DELAYED | DESCRIBE | DOCUMENT
    | DISABLE | DISCARD | DISCONNECT | DIV | DDL | DML | DO | DOMAIN | DRIVER | DUPLICATE
    | ELEMENTS | EMPTY_KW | ENABLE | ENCODING | ENCRYPTION | ENFORCED | ENGINE | EVENT | EVERY
    | ERROR | ERRORS | EXCHANGE | EXCLUDE | EXCLUDING | EXCLUSIVE | EXTENSION
    | EXEC | EXECUTE | EXPLAIN | EXPLICIT | EXTEND | EXTENDED | EXTRACT | EXTERNAL
    | FILTER | FIELDS | FINAL_KW | FIRST | FILL | FLUSH | FOLLOWING | FOLLOWS | FORMAT | FULL | FULLTEXT | GENERATED
    | GRANT | GROUP_CONCAT | GROUPING | GROUPS
    | HASH | HIGH | HISTORY
    | AFTER | ENDS
    | ONE | OPTIONS | PER
    | SLAVE | STALENESS | STARTS | STEP
    | IDENTIFIED | IDENTITY | IGNORE | INCLUDE | INCLUDING | INCREMENT | INTERPOLATE
    | INDEX | INFORMATION | INSERT | INTERLEAVE | INVALIDATE | INVERSE | INVISIBLE | ISNULL
    | KEEP | KEY | KEYS | KILL
    | LAST | LEADING | LESS | LEVEL | LINES | LOAD | LOCAL | LOCALTIME | LOCALTIMESTAMP | LOCK | LOCKED | LOG | LOOP | LOW
    | MACRO | MATCH | MATCHED | MATERIALIZED | MAX | MAXVALUE | MEASURES | MIN | MINVALUE
    | MODE | MODIFY
    | NAMES | NAME | NEVER | NEXT | NEXTVAL | NOCACHE | NOLOCK | NONE | NOTNULL | NULLS | NOWAIT
    | OF | OFF | OPTIONALLY | OPEN | ORDINALITY | OVER | OVERFLOW | OVERRIDING | OVERWRITE
    | PADDING | PARALLEL | PARSER | PARTITION | PARTITIONING | PAST | PATH | PATTERN_KW | PERCENT | PLACING | PLAN | POLICY | PRESERVE | PRECEDES | PRAGMA | PRIOR | PRIVILEGES | PROCEDURE | PUBLIC | PUBLICATION | PURGE
    | QUERY | QUICK
    | RANGE | READ | REBUILD | RECURSIVE | REFRESH | REGEXP
    | REJECT | RENAME | REPLACE | RESET | RESTART | RESUME | RESTRICT | ROLE | RUNNING
    | RETURN | RETURNS | RETURNING | ROLLBACK | ROLLUP | RLIKE
    | SAMPLE | SAVEPOINT | SCHEDULE | SCHEMA | SEPARATOR | SESSION | SETTINGS | SHOW | SUBSCRIPTION | SUBSET | SUMMARY
    | START | STRICT | TABLES | TABLESPACE | TABLESAMPLE | TEMPORARY | TEMP | TIMING
    | TIES | TRAILING | TRIGGER | TRIM | TRY_CAST | TYPE
    | UNLOGGED | UNSIGNED | UNNEST | VALIDATE | VERBOSE | VERIFY | VERSION | VISIBLE | VOLATILE
    | WAL | WITHIN | WITHOUT | WORK | ZONE
    | XMLTABLE
    | XMLNAMESPACES
    | XMLPARSE | XMLSERIALIZE | ZEROFILL
    | YEAR | MONTH | DAY | HOUR | MINUTE | SECOND
    | YAML
    ;

// ══════════════════════════════════════════════
// Pipe SQL (BigQuery-style piped queries)
// ══════════════════════════════════════════════

fromQuery
    : FROM? fromItem joinClause* pipeOperator+
    | FROM fromItem joinClause* fromFirstTail?   // #2643 DuckDB FROM-first：FROM t [SELECT ...] [WHERE ...]
    ;

// FROM-first 的 selectBody 后续子句（SELECT 起，到语句尾子句；整体挂 FromQuery.SelectBody 透传）
fromFirstTail
    : SELECT (DISTINCT distinctOnClause? | DISTINCTROW | ALL)? selectColumnList
      intoClause? whereClause? groupByClause? havingClause? windowClause? qualifyClause?
      orderByClause? limitClause? offsetClause? fetchClause?
    ;

pipeOperator
    : PIPE_GT SELECT selectColumnList                                                                          #selectPipeOp
    | PIPE_GT WHERE expression                                                                                 #wherePipeOp
    | PIPE_GT AGGREGATE selectColumnList (GROUP BY expression (COMMA expression)*)? (HAVING expression)?        #aggregatePipeOp
    | PIPE_GT ORDER BY orderByItem (COMMA orderByItem)*                                                        #orderByPipeOp
    | PIPE_GT LIMIT expression (OFFSET expression)?                                                            #limitPipeOp
    | PIPE_GT (joinType JOIN | JOIN) tableOrSubquery joinCondition?                                            #joinPipeOp
    | PIPE_GT AS alias                                                                                         #asPipeOp
    | PIPE_GT CALL identifier (OPENING_PAREN expressionList? CLOSING_PAREN)?                                   #callPipeOp
    | PIPE_GT DROP identifier (COMMA identifier)*                                                              #dropPipeOp
    | PIPE_GT EXTEND expression (AS? alias)?                                                                   #extendPipeOp
    | PIPE_GT RENAME identifier AS identifier (COMMA identifier AS identifier)*                                #renamePipeOp
    | PIPE_GT SET assignmentItem (COMMA assignmentItem)*                                                       #setPipeOp
    | PIPE_GT PIVOT (identifier OPENING_PAREN selectColumnList CLOSING_PAREN)? IN OPENING_PAREN expressionList CLOSING_PAREN  #pivotPipeOp
    | PIPE_GT UNPIVOT (identifier OPENING_PAREN selectColumnList CLOSING_PAREN)? IN OPENING_PAREN expressionList CLOSING_PAREN #unpivotPipeOp
    | PIPE_GT TABLESAMPLE expression                                                                           #tableSamplePipeOp
    | PIPE_GT WINDOW identifier AS windowSpecification                                                         #windowPipeOp
    | PIPE_GT setOperator OPENING_PAREN selectStatement CLOSING_PAREN                                          #setOperationPipeOp
    ;
