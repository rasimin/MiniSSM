// ====================================================================
// MiniSSMS - Insert Field-Value Pair Highlighting
// Automatically matches and highlights corresponding Column and Value
// when selecting/blocking or placing cursor in an INSERT statement.
// ====================================================================

var insertMatchDecorations = [];
var insertHighlightTimer = null;

function cleanExpressionRange(sql, start, end) {
    var i = start;
    var len = Math.min(sql.length, end);

    // Skip leading whitespace and comments
    while (i < len) {
        var c = sql[i];
        if (/\s/.test(c)) {
            i++;
        } else if (c === '-' && sql[i + 1] === '-') {
            i += 2;
            while (i < len && sql[i] !== '\n') i++;
            if (i < len && sql[i] === '\n') i++;
        } else if (c === '/' && sql[i + 1] === '*') {
            i += 2;
            while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
            if (i < len) i += 2;
        } else {
            break;
        }
    }

    var actualStart = i;
    var lastCodeEnd = actualStart;

    while (i < len) {
        var ch = sql[i];
        if (!ch || /\s/.test(ch)) {
            i++;
            continue;
        }

        if (ch === '-' && sql[i + 1] === '-') {
            i += 2;
            while (i < len && sql[i] !== '\n') i++;
            continue;
        } else if (ch === '/' && sql[i + 1] === '*') {
            i += 2;
            while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
            if (i < len) i += 2;
            continue;
        } else if (ch === "'") {
            i++;
            while (i < len) {
                if (sql[i] === "'") {
                    if (sql[i + 1] === "'") i += 2;
                    else { i++; break; }
                } else {
                    i++;
                }
            }
            lastCodeEnd = i;
        } else if (ch === '[') {
            i++;
            while (i < len && sql[i] !== ']') i++;
            if (i < len) i++;
            lastCodeEnd = i;
        } else if (ch === '"') {
            i++;
            while (i < len && sql[i] !== '"') i++;
            if (i < len) i++;
            lastCodeEnd = i;
        } else {
            i++;
            lastCodeEnd = i;
        }
    }

    var actualEnd = Math.max(actualStart, lastCodeEnd);
    return {
        start: actualStart,
        end: actualEnd,
        text: sql.substring(actualStart, actualEnd).trim()
    };
}

function parseSqlInserts(sql) {
    var len = sql.length;
    var i = 0;

    function skipWhitespaceAndComments() {
        while (i < len) {
            var ch = sql[i];
            if (ch === ' ' || ch === '\t' || ch === '\r' || ch === '\n') {
                i++;
            } else if (ch === '-' && sql[i + 1] === '-') {
                i += 2;
                while (i < len && sql[i] !== '\n') i++;
                if (i < len && sql[i] === '\n') i++;
            } else if (ch === '/' && sql[i + 1] === '*') {
                i += 2;
                while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
                if (i < len) i += 2;
            } else {
                break;
            }
        }
    }

    function readWord() {
        skipWhitespaceAndComments();
        if (i >= len) return null;
        var start = i;
        var ch = sql[i];
        if (ch === '[') {
            i++;
            while (i < len && sql[i] !== ']') i++;
            if (i < len) i++;
            return { text: sql.substring(start, i), start: start, end: i, isIdentifier: true };
        } else if (ch === '"') {
            i++;
            while (i < len && sql[i] !== '"') i++;
            if (i < len) i++;
            return { text: sql.substring(start, i), start: start, end: i, isIdentifier: true };
        } else if (/[a-zA-Z0-9_#@]/.test(ch)) {
            while (i < len && /[a-zA-Z0-9_#@]/.test(sql[i])) i++;
            return { text: sql.substring(start, i), start: start, end: i, isIdentifier: true };
        } else {
            i++;
            return { text: ch, start: start, end: i, isPunct: true };
        }
    }

    var inserts = [];

    while (i < len) {
        skipWhitespaceAndComments();
        if (i >= len) break;

        var word = readWord();
        if (!word) break;

        if (word.text && word.text.toUpperCase() === 'INSERT') {
            var insertStart = word.start;
            skipWhitespaceAndComments();

            var next = readWord();
            if (next && next.text.toUpperCase() === 'INTO') {
                next = readWord();
            }

            var tableName = '';
            while (next && (next.isIdentifier || next.text === '.')) {
                tableName += next.text;
                skipWhitespaceAndComments();
                if (i < len && sql[i] === '.') {
                    i++;
                    tableName += '.';
                    next = readWord();
                } else {
                    break;
                }
            }

            // Check if WITH (hint)
            var savedHint = i;
            var hintCheck = readWord();
            if (hintCheck && hintCheck.text.toUpperCase() === 'WITH') {
                skipWhitespaceAndComments();
                if (i < len && sql[i] === '(') {
                    i++;
                    var pDepth = 1;
                    while (i < len && pDepth > 0) {
                        if (sql[i] === '(') pDepth++;
                        else if (sql[i] === ')') pDepth--;
                        i++;
                    }
                }
            } else {
                i = savedHint;
            }

            skipWhitespaceAndComments();
            // Expecting '(' for column list
            if (i < len && sql[i] === '(') {
                var colListOpen = i;
                i++; // skip '('
                
                var columns = [];
                var itemStart = i;
                var rawItemStart = colListOpen;
                var colDepth = 1;

                while (i < len && colDepth > 0) {
                    skipWhitespaceAndComments();
                    if (i >= len) break;

                    var ch = sql[i];
                    if (ch === '(') {
                        colDepth++;
                        i++;
                    } else if (ch === ')') {
                        colDepth--;
                        if (colDepth === 0) {
                            var cleaned = cleanExpressionRange(sql, itemStart, i);
                            if (cleaned.text.length > 0) {
                                columns.push({
                                    index: columns.length,
                                    name: cleaned.text.replace(/^[\[\s\.]+|[\]\s]+$/g, '').replace(/^[a-zA-Z0-9_#@]+\./, ''),
                                    rawText: cleaned.text,
                                    rawStart: rawItemStart,
                                    rawEnd: i,
                                    start: cleaned.start,
                                    end: cleaned.end
                                });
                            }
                            i++; // skip ')'
                            break;
                        } else {
                            i++;
                        }
                    } else if (ch === ',' && colDepth === 1) {
                        var cleaned = cleanExpressionRange(sql, itemStart, i);
                        if (cleaned.text.length > 0) {
                            columns.push({
                                index: columns.length,
                                name: cleaned.text.replace(/^[\[\s\.]+|[\]\s]+$/g, '').replace(/^[a-zA-Z0-9_#@]+\./, ''),
                                rawText: cleaned.text,
                                rawStart: rawItemStart,
                                rawEnd: i,
                                start: cleaned.start,
                                end: cleaned.end
                            });
                        }
                        i++; // skip ','
                        rawItemStart = i;
                        itemStart = i;
                    } else if (ch === '[') {
                        i++;
                        while (i < len && sql[i] !== ']') i++;
                        if (i < len) i++;
                    } else if (ch === '"') {
                        i++;
                        while (i < len && sql[i] !== '"') i++;
                        if (i < len) i++;
                    } else if (ch === '-' && sql[i + 1] === '-') {
                        i += 2;
                        while (i < len && sql[i] !== '\n') i++;
                    } else if (ch === '/' && sql[i + 1] === '*') {
                        i += 2;
                        while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
                        if (i < len) i += 2;
                    } else {
                        i++;
                    }
                }

                // Check for optional OUTPUT
                skipWhitespaceAndComments();
                var checkOutput = readWord();
                if (checkOutput && checkOutput.text.toUpperCase() === 'OUTPUT') {
                    while (i < len) {
                        var peek = readWord();
                        if (peek) {
                            var kw = peek.text.toUpperCase();
                            if (kw === 'VALUES' || kw === 'SELECT') {
                                i = peek.start;
                                break;
                            }
                        }
                    }
                } else if (checkOutput) {
                    i = checkOutput.start;
                }

                skipWhitespaceAndComments();
                var nextKw = readWord();
                var values = [];
                var isSelect = false;

                if (nextKw && nextKw.text.toUpperCase() === 'VALUES') {
                    skipWhitespaceAndComments();
                    while (i < len && sql[i] === '(') {
                        var valRowOpen = i;
                        i++; // skip '('
                        var rowDepth = 1;
                        var itemValStart = i;
                        var rawValStart = valRowOpen;
                        var caseDepth = 0;
                        var rowValues = [];

                        while (i < len && rowDepth > 0) {
                            skipWhitespaceAndComments();
                            if (i >= len) break;

                            var c = sql[i];
                            if (c === '(') {
                                rowDepth++;
                                i++;
                            } else if (c === ')') {
                                rowDepth--;
                                if (rowDepth === 0) {
                                    var cleaned = cleanExpressionRange(sql, itemValStart, i);
                                    if (cleaned.text.length > 0) {
                                        rowValues.push({
                                            index: rowValues.length,
                                            text: cleaned.text,
                                            rawStart: rawValStart,
                                            rawEnd: i,
                                            start: cleaned.start,
                                            end: cleaned.end
                                        });
                                    }
                                    i++; // skip closing ')'
                                    break;
                                } else {
                                    i++;
                                }
                            } else if (c === ',' && rowDepth === 1 && caseDepth === 0) {
                                var cleaned = cleanExpressionRange(sql, itemValStart, i);
                                if (cleaned.text.length > 0) {
                                    rowValues.push({
                                        index: rowValues.length,
                                        text: cleaned.text,
                                        rawStart: rawValStart,
                                        rawEnd: i,
                                        start: cleaned.start,
                                        end: cleaned.end
                                    });
                                }
                                i++; // skip ','
                                rawValStart = i;
                                itemValStart = i;
                            } else if (c === "'") {
                                i++;
                                while (i < len) {
                                    if (sql[i] === "'") {
                                        if (sql[i + 1] === "'") i += 2;
                                        else { i++; break; }
                                    } else {
                                        i++;
                                    }
                                }
                            } else if (c === '-' && sql[i + 1] === '-') {
                                i += 2;
                                while (i < len && sql[i] !== '\n') i++;
                            } else if (c === '/' && sql[i + 1] === '*') {
                                i += 2;
                                while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
                                if (i < len) i += 2;
                            } else if (/[a-zA-Z]/.test(c)) {
                                var wStart = i;
                                while (i < len && /[a-zA-Z0-9_]/.test(sql[i])) i++;
                                var w = sql.substring(wStart, i).toUpperCase();
                                if (w === 'CASE') caseDepth++;
                                else if (w === 'END') caseDepth = Math.max(0, caseDepth - 1);
                            } else {
                                i++;
                            }
                        }

                        if (values.length === 0) {
                            values = rowValues;
                        }

                        skipWhitespaceAndComments();
                        if (i < len && sql[i] === ',') {
                            i++;
                            skipWhitespaceAndComments();
                        } else {
                            break;
                        }
                    }
                } else if (nextKw && nextKw.text.toUpperCase() === 'SELECT') {
                    isSelect = true;
                    skipWhitespaceAndComments();
                    var selPDepth = 0;
                    var caseDepth = 0;
                    var itemValStart = i;
                    var rawValStart = nextKw.end;

                    while (i < len) {
                        skipWhitespaceAndComments();
                        if (i >= len) break;

                        var c = sql[i];
                        if (selPDepth === 0 && caseDepth === 0) {
                            if (/[a-zA-Z;]/.test(c)) {
                                var peekPos = i;
                                var w = readWord();
                                var wText = w ? w.text.toUpperCase() : '';
                                if (wText === 'FROM' || wText === 'WHERE' || wText === 'GROUP' ||
                                    wText === 'HAVING' || wText === 'ORDER' || wText === 'UNION' ||
                                    wText === 'EXCEPT' || wText === 'INTERSECT' || wText === ';' ||
                                    wText === 'GO' || wText === 'INSERT' || wText === 'UPDATE' ||
                                    wText === 'DELETE') {
                                    var cleaned = cleanExpressionRange(sql, itemValStart, peekPos);
                                    if (cleaned.text.length > 0) {
                                        values.push({
                                            index: values.length,
                                            text: cleaned.text,
                                            rawStart: rawValStart,
                                            rawEnd: peekPos,
                                            start: cleaned.start,
                                            end: cleaned.end
                                        });
                                    }
                                    i = peekPos;
                                    break;
                                } else {
                                    i = peekPos;
                                }
                            }
                        }

                        if (c === '(') {
                            selPDepth++;
                            i++;
                        } else if (c === ')') {
                            if (selPDepth > 0) selPDepth--;
                            else break;
                            i++;
                        } else if (c === ',' && selPDepth === 0 && caseDepth === 0) {
                            var cleaned = cleanExpressionRange(sql, itemValStart, i);
                            if (cleaned.text.length > 0) {
                                values.push({
                                    index: values.length,
                                    text: cleaned.text,
                                    rawStart: rawValStart,
                                    rawEnd: i,
                                    start: cleaned.start,
                                    end: cleaned.end
                                });
                            }
                            i++; // skip ','
                            rawValStart = i;
                            itemValStart = i;
                        } else if (c === "'") {
                            i++;
                            while (i < len) {
                                if (sql[i] === "'") {
                                    if (sql[i + 1] === "'") i += 2;
                                    else { i++; break; }
                                } else {
                                    i++;
                                }
                            }
                        } else if (c === '-' && sql[i + 1] === '-') {
                            i += 2;
                            while (i < len && sql[i] !== '\n') i++;
                        } else if (c === '/' && sql[i + 1] === '*') {
                            i += 2;
                            while (i < len && !(sql[i] === '*' && sql[i + 1] === '/')) i++;
                            if (i < len) i += 2;
                        } else if (/[a-zA-Z]/.test(c)) {
                            var wStart = i;
                            while (i < len && /[a-zA-Z0-9_]/.test(sql[i])) i++;
                            var w = sql.substring(wStart, i).toUpperCase();
                            if (w === 'CASE') caseDepth++;
                            else if (w === 'END') caseDepth = Math.max(0, caseDepth - 1);
                        } else {
                            i++;
                        }
                    }
                }

                inserts.push({
                    start: insertStart,
                    end: i,
                    tableName: tableName,
                    columns: columns,
                    values: values,
                    isSelect: isSelect
                });
            }
        }
    }

    return inserts;
}

function findEnclosingInsert(sql, cursorOffset) {
    if (!sql || cursorOffset == null || cursorOffset < 0) return null;

    var upper = sql.toUpperCase();
    var searchPos = cursorOffset;

    while (searchPos >= 0) {
        var insertIdx = upper.lastIndexOf('INSERT', searchPos);
        if (insertIdx === -1) return null;

        var before = insertIdx > 0 ? sql[insertIdx - 1] : ' ';
        var after = insertIdx + 6 < sql.length ? sql[insertIdx + 6] : ' ';
        if (!/[\s;(\[]/.test(before) || !/[\s]/.test(after)) {
            searchPos = insertIdx - 1;
            continue;
        }

        var snippetLen = Math.min(sql.length - insertIdx, 25000);
        var parsed = parseSqlInserts(sql.substring(insertIdx, insertIdx + snippetLen));
        if (parsed && parsed.length > 0) {
            var stmt = parsed[0];
            stmt.start += insertIdx;
            stmt.end += insertIdx;
            stmt.columns.forEach(function(c) {
                c.start += insertIdx;
                c.end += insertIdx;
                c.rawStart += insertIdx;
                c.rawEnd += insertIdx;
            });
            stmt.values.forEach(function(v) {
                v.start += insertIdx;
                v.end += insertIdx;
                v.rawStart += insertIdx;
                v.rawEnd += insertIdx;
            });

            if (cursorOffset >= stmt.start && cursorOffset <= stmt.end) {
                return stmt;
            }
        }

        searchPos = insertIdx - 1;
        break;
    }
    return null;
}

function findMatchAtOffset(stmt, cursorOffset, selStart, selEnd) {
    if (!stmt) return null;

    var hasSelection = (selStart != null && selEnd != null && selStart !== selEnd);

    // 1. Check if cursor or selection is on a column
    for (var idx = 0; idx < stmt.columns.length; idx++) {
        var col = stmt.columns[idx];
        var isMatch = false;
        if (hasSelection) {
            if (Math.max(col.start, selStart) < Math.min(col.end, selEnd) ||
                (selStart >= col.rawStart && selEnd <= col.rawEnd)) {
                isMatch = true;
            }
        } else {
            if (cursorOffset >= col.rawStart && cursorOffset <= col.rawEnd) {
                isMatch = true;
            }
        }

        if (isMatch) {
            var val = (idx < stmt.values.length) ? stmt.values[idx] : null;
            return {
                stmt: stmt,
                matchedColumn: col,
                matchedValue: val,
                index: idx,
                source: 'column'
            };
        }
    }

    // 2. Check if cursor or selection is on a value
    for (var idx = 0; idx < stmt.values.length; idx++) {
        var val = stmt.values[idx];
        var isMatch = false;
        if (hasSelection) {
            if (Math.max(val.start, selStart) < Math.min(val.end, selEnd) ||
                (selStart >= val.rawStart && selEnd <= val.rawEnd)) {
                isMatch = true;
            }
        } else {
            if (cursorOffset >= val.rawStart && cursorOffset <= val.rawEnd) {
                isMatch = true;
            }
        }

        if (isMatch) {
            var col = (idx < stmt.columns.length) ? stmt.columns[idx] : null;
            return {
                stmt: stmt,
                matchedColumn: col,
                matchedValue: val,
                index: idx,
                source: 'value'
            };
        }
    }

    return null;
}

function updateInsertHighlight(editorInstance, selection) {
    if (!editorInstance) return;

    var model = editorInstance.getModel();
    if (!model) {
        clearInsertHighlight();
        return;
    }

    // Avoid highlighting during huge multi-line selections (> 3 lines)
    if (selection && (selection.endLineNumber - selection.startLineNumber > 3)) {
        clearInsertHighlight();
        return;
    }

    try {
        var pos = editorInstance.getPosition();
        if (!pos) {
            clearInsertHighlight();
            return;
        }

        var cursorOffset = model.getOffsetAt(pos);
        var selStart = selection ? model.getOffsetAt({ lineNumber: selection.startLineNumber, column: selection.startColumn }) : cursorOffset;
        var selEnd = selection ? model.getOffsetAt({ lineNumber: selection.endLineNumber, column: selection.endColumn }) : cursorOffset;

        var fullSql = model.getValue();
        var stmt = findEnclosingInsert(fullSql, cursorOffset);
        if (!stmt) {
            clearInsertHighlight();
            return;
        }

        var match = findMatchAtOffset(stmt, cursorOffset, selStart, selEnd);
        if (!match) {
            clearInsertHighlight();
            return;
        }

        var decorations = [];
        var colCount = stmt.columns.length;
        var valCount = stmt.values.length;
        var countMismatch = (colCount !== valCount);
        var warningText = countMismatch
            ? '\n\n---\n> ⚠️ **Notice:** Column count (' + colCount + ') does not match value count (' + valCount + ')!'
            : '';

        var fieldName = match.matchedColumn ? match.matchedColumn.name : ('[Column #' + (match.index + 1) + ']');
        var valuePreview = match.matchedValue ? match.matchedValue.text : '(No value assigned)';

        // 1. Column Decoration
        if (match.matchedColumn) {
            var colStartPos = model.getPositionAt(match.matchedColumn.start);
            var colEndPos = model.getPositionAt(match.matchedColumn.end);
            var colRange = new monaco.Range(colStartPos.lineNumber, colStartPos.column, colEndPos.lineNumber, colEndPos.column);

            decorations.push({
                range: colRange,
                options: {
                    inlineClassName: 'sql-insert-match-field',
                    hoverMessage: {
                        value: '### 📍 INSERT Column #' + (match.index + 1) + '\n' +
                               '**Field:** `' + fieldName + '`  \n' +
                               '**Target:** `' + (stmt.tableName || 'Table') + '`\n\n' +
                               '**Insert Value:**\n```sql\n' + valuePreview + '\n```' +
                               warningText
                    },
                    overviewRuler: {
                        color: '#ffd54f',
                        position: monaco.editor.OverviewRulerLane.Right
                    }
                }
            });
        }

        // 2. Value Decoration
        if (match.matchedValue) {
            var valStartPos = model.getPositionAt(match.matchedValue.start);
            var valEndPos = model.getPositionAt(match.matchedValue.end);
            var valRange = new monaco.Range(valStartPos.lineNumber, valStartPos.column, valEndPos.lineNumber, valEndPos.column);

            decorations.push({
                range: valRange,
                options: {
                    inlineClassName: 'sql-insert-match-value',
                    hoverMessage: {
                        value: '### 💡 INSERT Value #' + (match.index + 1) + '\n' +
                               '**Target Field:** `' + fieldName + '`  \n' +
                               '**Target Table:** `' + (stmt.tableName || 'Table') + '`\n\n' +
                               '**Value Expression:**\n```sql\n' + match.matchedValue.text + '\n```' +
                               warningText
                    },
                    overviewRuler: {
                        color: '#ffd54f',
                        position: monaco.editor.OverviewRulerLane.Right
                    }
                }
            });
        }

        insertMatchDecorations = editorInstance.deltaDecorations(insertMatchDecorations, decorations);
    } catch (err) {
        console.error('Error in updateInsertHighlight:', err);
    }
}

function clearInsertHighlight() {
    if (editor && insertMatchDecorations && insertMatchDecorations.length > 0) {
        insertMatchDecorations = editor.deltaDecorations(insertMatchDecorations, []);
    }
}

